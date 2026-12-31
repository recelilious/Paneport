// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Security;
using Paneport.Core.Classification;
using Paneport.Core.Dock;
using Paneport.Core.Downloads;
using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Storage;

namespace Paneport.Core.Launch;

/// <summary>How an installed Steam title's program files compare with what Steam sent.</summary>
public enum ProgramFilesVerdict
{
    /// <summary>Every file that counts is as the manifests give it, and none is missing.</summary>
    Same,

    /// <summary>A program file or <c>steam_appid.txt</c> that no manifest names is there.</summary>
    Added,

    /// <summary>A file does not have the length or the content that its manifest gives.</summary>
    Changed,

    /// <summary>A program file that a manifest names is not there.</summary>
    Missing,

    /// <summary>A file or folder could not be read, so nothing is known about it.</summary>
    Unreadable,

    /// <summary>A link is in the title's folder, or the folder itself is one.</summary>
    Link,

    /// <summary>The installed manifests are missing or damaged.</summary>
    NoManifests,
}

/// <summary>The answer of one comparison, and what it cost.</summary>
/// <param name="Verdict">How the files compare.</param>
/// <param name="FilePath">
/// The first file found that stands in the way, relative to the title's folder, with forward
/// slashes, for the title's page: it never goes into a log. Empty when no file is named.
/// </param>
public sealed record ProgramFilesComparison(ProgramFilesVerdict Verdict, string FilePath)
{
    /// <summary>Gets how many files had their content compared.</summary>
    public int Files { get; init; }

    /// <summary>Gets how many bytes were read from the title's folder.</summary>
    public long BytesRead { get; init; }

    /// <summary>Gets how long the comparison took.</summary>
    public long Milliseconds { get; init; }
}

/// <summary>
/// Compares a Steam title's program files with its installed depot manifests, as a start without
/// Steam asks (C-0007 section 5 (c)). It only reads, follows no link and runs off the caller's
/// thread.
/// </summary>
/// <remarks>
/// The files that it looks at come from a walk of the folder that it makes itself, for this start,
/// with <see cref="FolderClassifier"/>'s own test of what a program file is. It takes no list of an
/// earlier scan: a scan is kept while the installed build stays the same, while the folder can
/// change at any time, so an older list would miss a file that was added since. A file that changes
/// after the walk is compared as it is when it is opened, and one that goes away then is
/// unreadable. The check cannot keep a writer out (on iOS the file system's locks are advisory),
/// so whoever starts a title on its answer has to see that no session runs meanwhile.
/// </remarks>
public sealed class ProgramFilesCheck
{
    private readonly LibraryFolders _folders;
    private readonly IFileSystem _files;
    private readonly InstalledTitles _installed;

    /// <summary>Creates the check.</summary>
    /// <param name="folders">The library's folders.</param>
    /// <param name="files">The file system the library uses.</param>
    /// <param name="log">The log.</param>
    public ProgramFilesCheck(LibraryFolders folders, IFileSystem files, ILog log)
    {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(log);
        _folders = folders;
        _files = files;
        _installed = new InstalledTitles(folders, files, log);
    }

    /// <summary>Compares the title's folder as it is now.</summary>
    /// <param name="install">The installed title.</param>
    /// <param name="cancellationToken">Cancels the comparison.</param>
    /// <returns>The answer and its cost.</returns>
    public Task<ProgramFilesComparison> CompareAsync(SteamInstall install, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);

        // Hashing a large game takes seconds, and a start is asked for on the UI's thread.
        return Task.Run(
            async () =>
            {
                var started = Stopwatch.GetTimestamp();
                var comparison = await PlanAsync(install.AppId, cancellationToken).ConfigureAwait(false) is { } expected
                    ? Compare(install.InstallFolder, expected.Plan, expected.Uncovered, cancellationToken)
                    : new ProgramFilesComparison(ProgramFilesVerdict.NoManifests, string.Empty);
                return comparison with { Milliseconds = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds };
            },
            cancellationToken);
    }

    // Wine keeps a link that a Windows program made as a name that ends in a question mark, and
    // follows it, so it counts as a link here as it does for the file manager.
    internal static bool IsKeptLink(string path) =>
        path.Split('/').Any(part => part.EndsWith(ClientFolderEntry.WineLinkSuffix));

    // Compares what a walk of the folder meets with the plan of the installed manifests. What needs
    // no reading of content comes first, so that a folder that cannot pass is refused at once.
    private static ProgramFilesComparison Compare(
        string folder, InstallPlan plan, HashSet<string> uncovered, CancellationToken cancellationToken)
    {
        var met = new List<(string Path, FolderFileKind Kind)>();
        ClassificationResult walked;
        try
        {
            walked = FolderClassifier.Classify(
                folder, null, null, (path, kind) => met.Add((path, kind)), false, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            // The walk does not say which folder it could not list, so no file is named.
            return new(ProgramFilesVerdict.Unreadable, string.Empty);
        }

        ProgramFilesComparison refuse(ProgramFilesVerdict verdict, string path) =>
            new(verdict, path) { BytesRead = walked.BytesRead };

        // The order of a listing is the file system's own; the answer should not hang on it.
        met.Sort(static (a, b) => string.CompareOrdinal(a.Path, b.Path));
        foreach (var (path, kind) in met)
        {
            if (kind == FolderFileKind.Link || IsKeptLink(path))
            {
                return refuse(ProgramFilesVerdict.Link, path);
            }

            if (kind == FolderFileKind.Unread)
            {
                return refuse(ProgramFilesVerdict.Unreadable, path);
            }
        }

        // Names match without regard to letter case, so two files on the disk that differ only in
        // it are both held against the one that the manifests name.
        var planned = new Dictionary<string, PlannedFile>(StringComparer.Ordinal);
        foreach (var file in plan.Files)
        {
            planned[PlaceRules.Key(file.Path)] = file;
        }

        var present = new HashSet<string>(StringComparer.Ordinal);
        var compared = new List<(string Path, PlannedFile File)>();
        foreach (var (path, kind) in met)
        {
            var key = PlaceRules.Key(path);
            present.Add(key);
            var counts = kind == FolderFileKind.Program
                || string.Equals(Path.GetFileName(path), FolderClassifier.AppIdFileName, StringComparison.OrdinalIgnoreCase);
            if (planned.TryGetValue(key, out var file))
            {
                // A .sys that Steam named is compared even when it holds no Windows program.
                if (counts || PlaceRules.IsProgramFile(key))
                {
                    compared.Add((path, file));
                }
            }
            else if (counts)
            {
                return refuse(ProgramFilesVerdict.Added, path);
            }
        }

        foreach (var file in plan.Files)
        {
            var key = PlaceRules.Key(file.Path);
            if (PlaceRules.IsProgramFile(key) && !present.Contains(key))
            {
                return refuse(ProgramFilesVerdict.Missing, file.Path);
            }
        }

        // One buffer for one chunk, which the plan holds to InstallPlan.MaxChunkLength.
        var buffer = new byte[plan.Chunks.Count == 0 ? 0 : plan.Chunks.Max(chunk => chunk.Length)];
        var files = 0;
        var bytes = walked.BytesRead;
        foreach (var (path, file) in compared)
        {
            files++;
            var verdict = uncovered.Contains(file.Path)
                ? ProgramFilesVerdict.Changed
                : CompareContent(folder, path, file, plan, buffer, ref bytes, cancellationToken);
            if (verdict != ProgramFilesVerdict.Same)
            {
                return new(verdict, path) { Files = files, BytesRead = bytes };
            }
        }

        return new(ProgramFilesVerdict.Same, string.Empty) { Files = files, BytesRead = bytes };
    }

    // One file held against its plan, chunk by chunk.
    internal static ProgramFilesVerdict CompareContent(
        string folder,
        string path,
        PlannedFile file,
        InstallPlan plan,
        byte[] buffer,
        ref long bytes,
        CancellationToken cancellationToken)
    {
        try
        {
            // Looked at again: a link may have taken the file's or a folder's place since the walk.
            if (SafeTree.RunsThroughLink(folder, path, includeLast: true))
            {
                return ProgramFilesVerdict.Link;
            }

            // A file that another holds for itself alone does not open, so it is unreadable. On iOS
            // nothing else is kept out, since the share mode is only an advisory lock there: a writer
            // can change the file while it is read or afterwards.
            using var handle = File.OpenHandle(
                InstallPath.Combine(folder, path), FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.SequentialScan);
            if (RandomAccess.GetLength(handle) != file.Size)
            {
                return ProgramFilesVerdict.Changed;
            }

            // The pieces cover the file from its start to its end, in order.
            foreach (var piece in file.Pieces)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var content = buffer.AsSpan(0, piece.Length);
                for (var read = 0; read < content.Length;)
                {
                    var count = RandomAccess.Read(handle, content[read..], piece.Offset + read);
                    if (count == 0)
                    {
                        return ProgramFilesVerdict.Changed;
                    }

                    read += count;
                    bytes += count;
                }

                if (ChunkVerifier.Check(plan.Chunks[piece.ChunkIndex].Chunk, content) != ChunkCheck.Matches)
                {
                    return ProgramFilesVerdict.Changed;
                }
            }

            return ProgramFilesVerdict.Same;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ProgramFilesVerdict.Unreadable;
        }
    }

    // The files that the installed manifests give, with several depots settled as the download
    // settles them; null when the app manifest or one of its depot manifests is missing or damaged.
    private async Task<(InstallPlan Plan, HashSet<string> Uncovered)?> PlanAsync(uint appId, CancellationToken cancellationToken)
    {
        var app = await _installed.LoadAsync(appId, logProblems: false, cancellationToken).ConfigureAwait(false);
        if (app is null || app.Depots.Count == 0)
        {
            return null;
        }

        var store = new DownloadFolder(_files, _folders.InstalledManifestsOf(appId));
        var manifests = new List<DepotManifestData>(app.Depots.Count);
        try
        {
            foreach (var depot in app.Depots)
            {
                var version = new DepotVersion(appId, depot.DepotId, depot.ManifestId);
                if (await store.LoadManifestAsync(version, cancellationToken).ConfigureAwait(false) is not { } manifest)
                {
                    return null;
                }

                manifests.Add(manifest);
            }

            var uncovered = new HashSet<string>(StringComparer.Ordinal);
            return (InstallPlan.Create(manifests, null, uncovered: uncovered), uncovered);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DownloadRefusedException)
        {
            return null;
        }
    }
}
