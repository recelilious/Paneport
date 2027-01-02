// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Paneport.Core.Compat;
using Paneport.Core.Downloads;

namespace Paneport.Core.Receiving;

/// <summary>
/// The list of everything that one transfer brings (docs/design/receiving.md section 4): what the browser sends, and
/// what the phone keeps on its disk with the number of its format.
/// </summary>
internal sealed class TransferList
{
    internal const int CurrentFormat = 1;
    internal const string FolderKind = "folder";
    internal const string ZipKind = "zip";
    // Files and empty folders together.
    internal const int MaxFiles = 200_000;

    internal const int ChoiceDigits = 16;

    // A name that is taken in the Import folder gets a number behind it, and still has to be a name.
    internal const int MaxNameBytes = 240;

    // iOS takes 1,024 bytes, and an import moves the folder to a place whose path can be longer than this one.
    internal const int MaxPathBytes = 950;

    /// <summary>Gets or sets the format of the phone's own file.</summary>
    public int Format { get; set; }

    /// <summary>Gets or sets whether it is a folder or a zip.</summary>
    public required string Kind { get; set; }

    /// <summary>Gets or sets the name of the top folder, or of the zip.</summary>
    public required string Name { get; set; }

    /// <summary>Gets or sets the files, in the order of the line of their bytes.</summary>
    public required List<TransferFile> Files { get; set; }

    /// <summary>
    /// Gets or sets the folders that hold nothing at all, below the top folder like a file's path. A zip has none.
    /// </summary>
    public List<string> Folders { get; set; } = [];

    /// <summary>
    /// Gets or sets the number that the browser's page made when the player chose, by which a list that is sent
    /// again is known, or null.
    /// </summary>
    public string? Choice { get; set; }

    internal bool IsZip => Kind == ZipKind;

    /// <summary>Gives where a file of the list lies below the folder of what arrives, with '/' between names.</summary>
    internal string PathInNew(TransferFile file) => PathInNew(file.Path);

    /// <summary>The same for the path of a file or a folder.</summary>
    internal string PathInNew(string path) => IsZip ? path : string.Concat(Name, "/", path);

    /// <summary>Reads what the browser sent and checks every rule but the space.</summary>
    internal static TransferList? Read(
        ReadOnlySpan<byte> json, string newFolder, out TransferRefusal refusal, out string? file)
    {
        file = null;
        refusal = TransferRefusal.BadList;
        if (Parse(json) is not { } list)
        {
            return null;
        }

        if (list.Files.Count == 0 || list.Files.Count + list.Folders.Count > MaxFiles)
        {
            refusal = list.Files.Count == 0 ? TransferRefusal.NoProgram : TransferRefusal.TooManyFiles;
            return null;
        }

        if (Check(list, newFolder, ref file) is { } fault)
        {
            refusal = fault;
            return null;
        }

        list.Format = CurrentFormat;
        return list;
    }

    /// <summary>Reads the phone's own file, or null.</summary>
    internal static TransferList? ReadOwn(ReadOnlySpan<byte> json) =>
        Parse(json) is { Format: CurrentFormat, Files.Count: > 0 } list
        && InstallPath.IsFolderName(list.Name)
        && (!list.IsZip || IsOneZip(list))
        && list.Files.All(entry => IsPath(entry.Path))
        && list.Folders.All(IsPath)
        && HasTrueSizes(list)
            ? list
            : null;

    internal byte[] ToBytes() =>
        JsonSerializer.SerializeToUtf8Bytes(this, TransferListJsonContext.Default.TransferList);

    // The number of the choice says nothing of what is to arrive.
    internal bool IsSame(TransferList other) =>
        Kind == other.Kind && Name == other.Name && Files.SequenceEqual(other.Files)
        && Folders.SequenceEqual(other.Folders);

    // The list, when it is JSON of the right shape, with no entry and no name missing.
    private static TransferList? Parse(ReadOnlySpan<byte> json)
    {
        try
        {
            var list = JsonSerializer.Deserialize(json, TransferListJsonContext.Default.TransferList);
            return list is { Kind: FolderKind or ZipKind } && list.Files.All(entry => entry?.Path is not null)
                && list.Folders.All(folder => folder is not null)
                ? list
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // The rules in their order: the first fault is the one that is told.
    private static TransferRefusal? Check(TransferList list, string newFolder, ref string? file)
    {
        if (!InstallPath.IsFolderName(list.Name) || Encoding.UTF8.GetByteCount(list.Name) > MaxNameBytes)
        {
            file = list.Name;
            return TransferRefusal.BadName;
        }

        if ((list.IsZip && !IsOneZip(list)) || (list.Choice is { } choice && !IsChoice(choice)))
        {
            return TransferRefusal.BadList;
        }

        // The folders follow the same rules for names and lengths as the files.
        var paths = list.Files.Select(entry => entry.Path).Concat(list.Folders);
        foreach (var path in paths)
        {
            if (!IsPath(path))
            {
                file = path;
                var isLong = path.Length > InstallPath.MaxLength;
                return isLong ? TransferRefusal.PathTooLong : TransferRefusal.BadName;
            }
        }

        if (!HasTrueSizes(list))
        {
            return TransferRefusal.BadList;
        }

        // Only lengths are compared, so that a list is refused on Windows and on Linux alike.
        var above = Encoding.UTF8.GetByteCount(newFolder) + 1;
        if (!list.IsZip)
        {
            above += Encoding.UTF8.GetByteCount(list.Name) + 1;
        }

        foreach (var path in paths)
        {
            if (above + Encoding.UTF8.GetByteCount(path) > MaxPathBytes)
            {
                file = path;
                return TransferRefusal.PathTooLong;
            }
        }

        if (FirstSameName(list) is { } same)
        {
            file = same;
            return TransferRefusal.SameNames;
        }

        return list.IsZip || list.Files.Any(IsProgram) ? null : TransferRefusal.NoProgram;
    }

    private static string? FirstSameName(TransferList list)
    {
        var table = new PathTable(null);
        foreach (var entry in list.Files)
        {
            try
            {
                // The table gives a folder that is spelled in two ways one spelling without a word.
                var node = table.AddFile(entry.Path, out var existed);
                if (existed || node.Canonical != entry.Path)
                {
                    return entry.Path;
                }
            }
            catch (DownloadRefusedException)
            {
                return entry.Path;
            }
        }

        // After the files, so that a folder where a file is, or below one, is found.
        var listed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var folder in list.Folders)
        {
            try
            {
                if (!listed.Add(folder) || table.AddFolder(folder) != folder)
                {
                    return folder;
                }
            }
            catch (DownloadRefusedException)
            {
                return folder;
            }
        }

        return null;
    }

    private static bool IsOneZip(TransferList list) =>
        list.Files is [var only] && only.Path == list.Name && list.Folders.Count == 0
        && list.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    private static bool IsChoice(string choice) => choice.Length == ChoiceDigits && choice.All(char.IsAsciiHexDigit);

    // The parser of paths takes a backslash for the end of a folder, which a browser never means by it.
    private static bool IsPath(string path) =>
        !path.Contains('\\', StringComparison.Ordinal) && InstallPath.TryParse(path, out _);

    private static bool HasTrueSizes(TransferList list)
    {
        var total = 0L;
        foreach (var entry in list.Files)
        {
            if (entry.Size < 0 || entry.Size > long.MaxValue - total)
            {
                return false;
            }

            total += entry.Size;
        }

        return true;
    }

    private static bool IsProgram(TransferFile entry) =>
        entry.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && TitleEntryRules.IsRelativePath(entry.Path);
}

/// <summary>One file of a list.</summary>
/// <param name="Path">Where it lies below the top folder, with '/' between names.</param>
/// <param name="Size">Its length in bytes.</param>
/// <param name="Time">When it was changed, in milliseconds since 1970.</param>
internal sealed record TransferFile(string Path, long Size, long Time);

// The source-generated JSON of a list, so that nothing reflects at run time. A number that is missing must not
// count as zero: a file would then pass for an empty one.
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(TransferList))]
internal sealed partial class TransferListJsonContext : JsonSerializerContext;
