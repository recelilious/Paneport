// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers.Binary;
using Paneport.Core.Compat;
using Paneport.Core.Dock;

namespace Paneport.Core.Classification;

/// <summary>Which marker a finding is about.</summary>
public enum ClassificationMarker
{
    /// <summary>The Steam API.</summary>
    SteamApi,

    /// <summary>
    /// A SteamStub wrapper on the main program, or for a Steam title on any program.
    /// </summary>
    SteamStub,
}

/// <summary>Why a marker is set.</summary>
public enum ClassificationReason
{
    /// <summary>A file with the Steam API's name is in the folder.</summary>
    SteamApiFile,

    /// <summary>A program file imports the Steam API.</summary>
    SteamApiImport,

    /// <summary>
    /// A program file could not be read as a PE image, or a file could not be opened at all, so the
    /// Steam API cannot be ruled out.
    /// </summary>
    UnreadableProgram,

    /// <summary>A program file's import tables could not be read to their end.</summary>
    UnreadableImports,

    /// <summary>
    /// The main program, or for a Steam title any program file, has a section named as SteamStub's
    /// wrapper section.
    /// </summary>
    WrapperSection,

    /// <summary>The main program could not be read as a PE image.</summary>
    UnreadableMainProgram,

    /// <summary>The main program has no entry point or no sections, or a section reaches past the file's end.</summary>
    MalformedMainProgram,

    /// <summary>The main program's entry point lies outside every section, or in a section without execution rights.</summary>
    EntryOutsideCode,

    /// <summary>The main program's entry point lies in a section that can be written and executed.</summary>
    WritableEntry,

    /// <summary>The main program's entry point lies in its last section.</summary>
    EntryInLastSection,

    /// <summary>
    /// No compatibility entry names a main program, so a SteamStub wrapper cannot be ruled out
    /// (docs/design/steam-classification.md section 4).
    /// </summary>
    NoMainProgram,

    /// <summary>
    /// A file or folder in the install folder is a link (a symbolic link or another reparse point).
    /// The classifier neither opens nor follows it, so what it points at is not ruled out as the
    /// Steam API. A link under the file name of the API is <see cref="SteamApiFile"/> instead.
    /// </summary>
    LinkNotFollowed,
}

/// <summary>One thing that the classifier found, or could not rule out.</summary>
/// <param name="Marker">The marker that it sets.</param>
/// <param name="Reason">Why it sets it.</param>
/// <param name="Path">
/// The file, relative to the install folder, with forward slashes; empty for a finding about no file,
/// such as <see cref="ClassificationReason.NoMainProgram"/>.
/// </param>
/// <param name="Certain">True when the marker was found, false when it only could not be ruled out.</param>
public sealed record ClassificationFinding(
    ClassificationMarker Marker, ClassificationReason Reason, string Path, bool Certain);

// What the walk took a file for, as it hands them out to the check before a start without Steam
// (Launch/ProgramFilesCheck). A file that it could not open might be a program.
internal enum FolderFileKind
{
    Program,
    Other,
    Unread,
    Link,
}

/// <summary>What the classifier computed for an install folder (C-0007 section 5).</summary>
/// <param name="Drm">
/// The computed classification: a marker that could not be ruled out is true, and <c>ceg</c> is
/// <see cref="CegStatus.Unknown"/>, since no file shows it.
/// </param>
/// <param name="Findings">What set each marker, empty for a clean folder.</param>
/// <param name="Machine">The machine of the main program, or null when it could not be read.</param>
public sealed record ClassificationResult(
    DrmClassification Drm, IReadOnlyList<ClassificationFinding> Findings, PeMachine? Machine)
{
    /// <summary>Gets how many files the walk met, of every kind.</summary>
    public int FilesSeen { get; init; }

    /// <summary>Gets how many bytes the classifier read from them.</summary>
    public long BytesRead { get; init; }
}

/// <summary>
/// The classifier of C-0007 section 5 for an install folder: it reads files and never changes them.
/// Its signals are listed with their sources in docs/design/pe-classifier.md.
/// </summary>
public static class FolderClassifier
{
    /// <summary>The section name that marks SteamStub's wrapper, a community report (pe-classifier.md).</summary>
    public const string WrapperSectionName = ".bind";

    internal const string AppIdFileName = "steam_appid.txt";

    private static readonly string[] s_apiNames = ["steam_api", "steam_api64"];

    // The names of files that Windows loads as programs. A file of another name that holds a PE
    // image, such as a plugin with a name of its own, counts as a program file too.
    private static readonly string[] s_programExtensions = [".exe", ".dll"];

    /// <summary>Classifies an install folder.</summary>
    /// <param name="installFolder">The folder's full path.</param>
    /// <param name="mainProgram">
    /// The main program, relative to the folder, with forward slashes; null when no entry names one,
    /// which leaves <c>steamStub</c> not ruled out.
    /// </param>
    /// <param name="cancellationToken">Cancels the classification between files.</param>
    /// <returns>The classification and what led to it.</returns>
    /// <exception cref="IOException">The folder or a file could not be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder or a file could not be read.</exception>
    public static ClassificationResult Classify(
        string installFolder, string? mainProgram, CancellationToken cancellationToken = default) =>
        Classify(installFolder, mainProgram, null, null, false, cancellationToken);

    // The same classification, which also hands out each file that it met, by its relative path
    // (empty for an install folder that is a link), so that what a program file is stays decided
    // here. A folder that Wine keeps as a link is handed out as one too and counts for nothing
    // else: it is empty, so no file's path would show it.
    //
    // wrapperAnywhere is for a Steam title, whose main program may be a launcher: the wrapper's
    // section then counts in every program file (C-0007 section 5).
    //
    // ownProgram is the program that a Steam title starts by itself, where the user chose another: it
    // is judged like the main one, so a choice takes no doubt about it away. One that is not in the
    // folder is such a doubt.
    internal static ClassificationResult Classify(
        string installFolder,
        string? mainProgram,
        string? ownProgram,
        Action<string, FolderFileKind>? met,
        bool wrapperAnywhere,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installFolder);
        if (mainProgram is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(mainProgram);
        }

        var findings = new List<ClassificationFinding>();
        var appIdFile = false;
        PeImage? main = null;
        PeImage? own = null;
        if (ownProgram == mainProgram)
        {
            ownProgram = null;
        }

        var filesSeen = 0;
        long bytesRead = 0;
        foreach (var entry in Walk(installFolder, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var file = entry.Path;
            var relative = Path.GetRelativePath(installFolder, file).Replace(Path.DirectorySeparatorChar, '/');
            if (relative == ".")
            {
                // The install folder itself, when it is a link.
                relative = string.Empty;
            }

            if (entry.IsKeptFolder)
            {
                met?.Invoke(relative, FolderFileKind.Link);
                continue;
            }

            filesSeen++;
            if (entry.IsLink)
            {
                // A link is neither opened nor followed: what it points at is not part of the install
                // folder, and it might point at the Steam API, so the API is not ruled out. A link under
                // the API's file name counts as found.
                findings.Add(IsApiFile(Path.GetFileName(file).TrimEnd(ClientFolderEntry.WineLinkSuffix))
                    ? new(ClassificationMarker.SteamApi, ClassificationReason.SteamApiFile, relative, true)
                    : new(ClassificationMarker.SteamApi, ClassificationReason.LinkNotFollowed, relative, false));
                met?.Invoke(relative, FolderFileKind.Link);
                continue;
            }

            var name = Path.GetFileName(file);
            if (string.Equals(name, AppIdFileName, StringComparison.OrdinalIgnoreCase))
            {
                appIdFile = true;
            }

            if (IsApiFile(name))
            {
                findings.Add(new(ClassificationMarker.SteamApi, ClassificationReason.SteamApiFile, relative, true));
            }

            var isMain = mainProgram is not null && string.Equals(relative, mainProgram, StringComparison.Ordinal);
            var isOwn = ownProgram is not null && string.Equals(relative, ownProgram, StringComparison.Ordinal);
            var named = s_programExtensions.Any(extension => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
            PeImage? image;
            bool looksLikeProgram;
            var opened = true;
            try
            {
                image = ReadProgram(file, named || isMain || isOwn, out looksLikeProgram, ref bytesRead);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A file that cannot be opened or read might hold the import: it leaves the Steam API
                // not ruled out, and the rest of the folder is still read (pe-classifier.md section 3).
                image = null;
                looksLikeProgram = false;
                opened = false;
            }

            if (isMain)
            {
                main = image;
            }
            else if (isOwn)
            {
                own = image;
            }

            var program = named || looksLikeProgram;
            met?.Invoke(relative, !opened ? FolderFileKind.Unread : program ? FolderFileKind.Program : FolderFileKind.Other);
            if (image is null)
            {
                if (program || !opened)
                {
                    findings.Add(new(ClassificationMarker.SteamApi, ClassificationReason.UnreadableProgram, relative, false));
                }

                // Where the wrapper's section counts in every program file, a program whose
                // sections cannot be read, or a file that did not open, leaves it not ruled out. A
                // file with no PE header is no program that could be wrapped. The case of the main
                // program and of the title's own is below.
                if (wrapperAnywhere && !isMain && !isOwn && (looksLikeProgram || !opened))
                {
                    findings.Add(new(ClassificationMarker.SteamStub, ClassificationReason.UnreadableProgram, relative, false));
                }

                continue;
            }

            // The section of the main program and of the title's own is found with their other signals.
            if (wrapperAnywhere && !isMain && !isOwn && HasWrapperSection(image))
            {
                findings.Add(new(ClassificationMarker.SteamStub, ClassificationReason.WrapperSection, relative, true));
            }

            if (image.Imports.Any(IsApiName))
            {
                findings.Add(new(ClassificationMarker.SteamApi, ClassificationReason.SteamApiImport, relative, true));
            }
            else if (!image.ImportsReadable)
            {
                findings.Add(new(ClassificationMarker.SteamApi, ClassificationReason.UnreadableImports, relative, false));
            }
        }

        if (mainProgram is null)
        {
            findings.Add(new(ClassificationMarker.SteamStub, ClassificationReason.NoMainProgram, string.Empty, false));
        }
        else
        {
            ClassifyMainProgram(main, mainProgram, findings);
        }

        if (ownProgram is not null)
        {
            ClassifyMainProgram(own, ownProgram, findings);
        }

        var drm = new DrmClassification
        {
            SteamApi = findings.Any(finding => finding.Marker == ClassificationMarker.SteamApi),
            SteamStub = findings.Any(finding => finding.Marker == ClassificationMarker.SteamStub),
            SteamAppIdFile = appIdFile,
            Ceg = CegStatus.Unknown,
        };
        return new ClassificationResult(drm, findings, main?.Machine) { FilesSeen = filesSeen, BytesRead = bytesRead };
    }

    // Walks the folder by hand, so that a link, whether to a file or to a folder, is reported and never
    // entered. Hidden and system files are included. A folder that cannot be listed throws.
    private static IEnumerable<WalkEntry> Walk(string root, CancellationToken cancellationToken)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = false,
            AttributesToSkip = 0,
            IgnoreInaccessible = false,
        };

        // The install folder itself may be a link (symlink, junction or other reparse point): it is
        // reported and not entered, like a link inside it.
        var rootInfo = new DirectoryInfo(root);
        // A folder that is missing reads as all attributes set (-1): that is not a link.
        var rootAttributes = rootInfo.Attributes;
        if ((int)rootAttributes != -1 && (rootAttributes.HasFlag(FileAttributes.ReparsePoint) || rootInfo.LinkTarget is not null))
        {
            yield return new WalkEntry(root, true);
            yield break;
        }

        var folders = new Stack<string>();
        folders.Push(root);
        while (folders.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var folder = folders.Pop();
            foreach (var info in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", options))
            {
                // .NET sets ReparsePoint on symlinks on Unix too, so the attribute is the whole test.
                if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    yield return new WalkEntry(info.FullName, true);
                }
                else if (info is DirectoryInfo)
                {
                    folders.Push(info.FullName);
                    if (info.Name.EndsWith(ClientFolderEntry.WineLinkSuffix))
                    {
                        yield return new WalkEntry(info.FullName, false, true);
                    }
                }
                else
                {
                    // Wine keeps a link to a file as a file of that name.
                    yield return new WalkEntry(info.FullName, info.Name.EndsWith(ClientFolderEntry.WineLinkSuffix));
                }
            }
        }
    }

    private readonly record struct WalkEntry(string Path, bool IsLink, bool IsKeptFolder = false);

    // The signals of the main program, or of the title's own. A named wrapper section is a finding;
    // anything unusual about the image, or no image, is a marker that cannot be ruled out, never a clean
    // program.
    private static void ClassifyMainProgram(PeImage? image, string path, List<ClassificationFinding> findings)
    {
        void add(ClassificationReason reason, bool certain = false) =>
            findings.Add(new(ClassificationMarker.SteamStub, reason, path, certain));

        if (image is null)
        {
            add(ClassificationReason.UnreadableMainProgram);
            return;
        }

        if (HasWrapperSection(image))
        {
            add(ClassificationReason.WrapperSection, certain: true);
        }

        if (image.Sections.Count == 0 || image.EntryPoint == 0 || image.SectionsTruncated || image.IsDll)
        {
            add(ClassificationReason.MalformedMainProgram);
            return;
        }

        var entry = image.SectionIndexOf(image.EntryPoint);
        if (entry < 0 || !image.Sections[entry].IsExecutable)
        {
            add(ClassificationReason.EntryOutsideCode);
            return;
        }

        if (image.Sections[entry].IsWritable)
        {
            add(ClassificationReason.WritableEntry);
        }

        if (image.Sections.Count > 1 && entry == image.Sections.Count - 1)
        {
            add(ClassificationReason.EntryInLastSection);
        }
    }

    private static bool HasWrapperSection(PeImage image) =>
        image.Sections.Any(section => string.Equals(section.Name, WrapperSectionName, StringComparison.OrdinalIgnoreCase));

    // Reads a file that is named like a program, or that starts like one. looksLikeProgram says
    // that the file starts with the signatures of a PE image, so a file that fails to read counts
    // as a program file whatever its name.
    private static PeImage? ReadProgram(string file, bool named, out bool looksLikeProgram, ref long bytesRead)
    {
        // No buffer: the stream's own 4096 bytes would make every read cost a block, and the count
        // would not be what was asked of the disk. The reads are small and few (pe-classifier.md).
        using var stream = new ReadCountingStream(
            new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0));
        try
        {
            looksLikeProgram = StartsLikeImage(stream);
            if (!named && !looksLikeProgram)
            {
                return null;
            }

            stream.Position = 0;
            return PeImage.Read(stream);
        }
        finally
        {
            bytesRead += stream.BytesRead;
        }
    }

    // Whether the file holds a Windows program whatever its name says, as Classify counts it.
    internal static bool StartsAsProgram(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        return StartsLikeImage(stream);
    }

    private static bool StartsLikeImage(Stream stream)
    {
        Span<byte> dos = stackalloc byte[64];
        if (stream.Length < dos.Length)
        {
            return false;
        }

        stream.Position = 0;
        stream.ReadExactly(dos);
        if (dos[0] != 'M' || dos[1] != 'Z')
        {
            return false;
        }

        long at = BinaryPrimitives.ReadUInt32LittleEndian(dos[0x3C..]);
        if (at + 4 > stream.Length)
        {
            return false;
        }

        Span<byte> signature = stackalloc byte[4];
        stream.Position = at;
        stream.ReadExactly(signature);
        return signature.SequenceEqual("PE\0\0"u8);
    }

    // Whether a file, or a link, has the name of the Steam API's library.
    private static bool IsApiFile(string name) =>
        IsApiName(name) && name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);

    // The name of an imported library or a file, with or without its extension and in any letter case.
    private static bool IsApiName(string name)
    {
        var bare = name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
        return s_apiNames.Any(api => string.Equals(bare, api, StringComparison.OrdinalIgnoreCase));
    }
}
