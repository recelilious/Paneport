// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Storage;

namespace Paneport.Core.Downloads;

// One title's folder under downloads/ (section 6): download.json, the manifests of the download,
// the journal and the files under assembly. A folder counts as a download only while download.json
// is there, so Delete removes that first.
internal sealed class DownloadFolder
{
    internal const string RecordName = "download.json";
    private const string JournalName = "chunks.journal";
    private const string FilesName = "files";
    private const string ManifestExtension = ".manifest";

    private readonly IFileSystem _files;

    internal DownloadFolder(IFileSystem files, string path)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentException.ThrowIfNullOrEmpty(path);
        _files = files;
        Path = path;
    }

    internal string Path { get; }

    // The folder that holds the files under assembly.
    internal string FilesPath => System.IO.Path.Combine(Path, FilesName);

    internal string JournalPath => System.IO.Path.Combine(Path, JournalName);

    // The file name of a depot's manifest, in a download's folder and in the installed one.
    internal static string ManifestNameOf(DepotVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return string.Create(CultureInfo.InvariantCulture, $"{version.DepotId}-{version.ManifestId}{ManifestExtension}");
    }

    internal static bool IsManifestName(string name) => name.EndsWith(ManifestExtension, StringComparison.Ordinal);

    internal string ManifestPathOf(DepotVersion version) => System.IO.Path.Combine(Path, ManifestNameOf(version));

    // Whether download.json is there, whatever it holds.
    internal bool HasRecord => _files.FileExists(System.IO.Path.Combine(Path, RecordName));

    // Returns the record, or null when it is missing, damaged or of another format.
    internal async Task<DownloadRecord?> LoadRecordAsync(CancellationToken cancellationToken)
    {
        if (!HasRecord)
        {
            return null;
        }

        var path = System.IO.Path.Combine(Path, RecordName);
        var bytes = await _files.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        return DownloadRecord.Parse(bytes);
    }

    // The title's name in a record that LoadRecordAsync cannot read, as one of a later build, or null.
    internal async Task<string?> LoadNameAsync(CancellationToken cancellationToken)
    {
        var bytes = await _files.ReadAllBytesAsync(System.IO.Path.Combine(Path, RecordName), cancellationToken).ConfigureAwait(false);
        return DownloadRecord.ParseName(bytes);
    }

    // Writes the record through a temporary file and replaces the old one in one step.
    internal async Task SaveRecordAsync(DownloadRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        await WriteReplacingAsync(System.IO.Path.Combine(Path, RecordName), record.ToBytes(), cancellationToken).ConfigureAwait(false);
    }

    internal async Task SaveManifestAsync(DepotVersion version, DepotManifestData manifest, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        await WriteReplacingAsync(ManifestPathOf(version), ManifestFileFormat.Write(manifest), cancellationToken).ConfigureAwait(false);
    }

    // Returns the manifest, or null when the file is missing or fails its check, so that the
    // caller fetches it again from Steam.
    internal async Task<DepotManifestData?> LoadManifestAsync(DepotVersion version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(version);
        var path = ManifestPathOf(version);
        if (!_files.FileExists(path))
        {
            return null;
        }

        var bytes = await _files.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        return ManifestFileFormat.Read(bytes, version.DepotId, version.ManifestId);
    }

    // The bytes that the journal of this folder holds for the plan, read without creating or
    // changing anything. The files are not looked at, so this can be more than what the read-back
    // later finds; it is what the check of free space needs before any file is created.
    internal long JournalledBytes(InstallPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        long bytes = 0;
        foreach (var index in ChunkJournal.Peek(JournalPath, plan))
        {
            bytes += plan.Chunks[index].BytesWritten;
        }

        return bytes;
    }

    // Opens the files and the journal of a plan. When the journal belongs to another plan, or is
    // missing while files are there, the files go first: nothing in them can be trusted.
    internal StagedFiles OpenStaging(InstallPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        _files.CreateDirectory(Path);
        if (!_files.FileExists(JournalPath))
        {
            SafeTree.DeleteTree(FilesPath);
        }

        var journal = ChunkJournal.Open(JournalPath, plan, () => SafeTree.DeleteTree(FilesPath));
        try
        {
            return new StagedFiles(FilesPath, plan, journal);
        }
        catch
        {
            journal.Dispose();
            throw;
        }
    }

    // Deletes the whole folder. download.json goes first, so that a folder that is half deleted
    // is not taken for a download.
    internal void Delete()
    {
        try
        {
            _files.DeleteFile(System.IO.Path.Combine(Path, RecordName));
        }
        catch (DirectoryNotFoundException)
        {
            // No folder, so no record.
            return;
        }

        SafeTree.DeleteTree(Path);
    }

    private async Task WriteReplacingAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        _files.CreateDirectory(Path);
        var temporary = path + ".tmp";
        await _files.WriteAllBytesAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
        _files.ReplaceFile(temporary, path);
    }
}
