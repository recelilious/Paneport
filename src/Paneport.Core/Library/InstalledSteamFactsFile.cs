// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;
using System.Text.Json.Serialization;
using Paneport.Core.Downloads;
using Paneport.Core.Launch;
using Paneport.Core.Steam;
using Paneport.Core.Storage;

namespace Paneport.Core.Library;

// facts.json beside the installed manifests of a title (library-and-downloads.md section 6). The
// commit of a download writes it, and a removal deletes it with the folder. It counts only while
// exactly the manifests that it names lie beside it, so one that an update left behind says
// nothing.
internal static class InstalledSteamFactsFile
{
    internal const string FileName = "facts.json";
    internal const int CurrentFormat = 1;

    // Far more than the launch options of any title, and little enough to read whole.
    internal const int MaxBytes = 1024 * 1024;

    // Writes the file through a temporary one, so that it is there whole or not at all.
    internal static async Task WriteAsync(IFileSystem files, string folder, InstalledSteamFacts facts, CancellationToken cancellationToken)
    {
        files.CreateDirectory(folder);
        var path = Path.Combine(folder, FileName);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(facts, InstalledSteamFactsJsonContext.Default.InstalledSteamFacts);
        await files.WriteAllBytesAsync(path + ".tmp", bytes, cancellationToken).ConfigureAwait(false);
        files.ReplaceFile(path + ".tmp", path);
    }

    // The facts of the title whose installed manifests are in the folder, or null when there are
    // none: no file, one that cannot be read, is too large, is damaged or of a newer version, or
    // one that belongs to other manifests than the ones that are there.
    internal static async Task<InstalledSteamFacts?> ReadAsync(IFileSystem files, string folder, CancellationToken cancellationToken)
    {
        var path = Path.Combine(folder, FileName);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MaxBytes)
            {
                return null;
            }

            var bytes = await files.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            var facts = JsonSerializer.Deserialize(bytes, InstalledSteamFactsJsonContext.Default.InstalledSteamFacts);
            if (facts is not { Format: CurrentFormat, Depots: not null, Steam: not null, Programs: not null, Folders: not null }
                || facts.Depots.Any(static depot => depot is null)
                || facts.Programs.Any(static program => program is null)
                || facts.Folders.Any(static one => one is null)
                || !facts.Steam.IsWhole())
            {
                return null;
            }

            var named = facts.Depots.Select(static depot => DownloadFolder.ManifestNameOf(new DepotVersion(0, depot.DepotId, depot.ManifestId)));
            var there = Directory.GetFiles(folder).Select(Path.GetFileName).OfType<string>().Where(DownloadFolder.IsManifestName);
            return named.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(there) ? facts : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    // The programs and working folders that the options name, as they are spelled on the disk. Only
    // one that the manifests name counts, so that a file of the user's never becomes the program.
    internal static (List<string> Programs, List<string> Folders) SpellingsOf(
        string installFolder,
        IReadOnlyList<DepotManifestData> manifests,
        IReadOnlyList<SteamLaunchOption> options)
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        var folders = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in manifests.SelectMany(static manifest => manifest.Files))
        {
            if (entry.IsLink || !InstallPath.TryParse(entry.Name, out var path))
            {
                continue;
            }

            if (entry.IsDirectory)
            {
                folders.TryAdd(SteamProgramRule.Fold(path), path);
            }
            else
            {
                files.TryAdd(SteamProgramRule.Fold(path), path);
            }

            for (var cut = path.LastIndexOf('/'); cut > 0; cut = path.LastIndexOf('/', cut - 1))
            {
                folders.TryAdd(SteamProgramRule.Fold(path[..cut]), path[..cut]);
            }
        }

        var programs = Spellings(installFolder, options.Select(static option => option.Executable), files);
        var workingFolders = Spellings(installFolder, options.Select(static option => option.WorkingDirectory?.TrimEnd('\\', '/')), folders);
        return (programs, workingFolders);
    }

    private static List<string> Spellings(string root, IEnumerable<string?> named, Dictionary<string, string> installed)
    {
        var found = new List<string>();
        foreach (var text in named)
        {
            if (SteamProgramRule.TryPath(text, out var path)
                && installed.TryGetValue(SteamProgramRule.Fold(path), out var manifestPath)
                && OnDisk(root, manifestPath) is { } spelling
                && !found.Contains(spelling, StringComparer.Ordinal))
            {
                found.Add(spelling);
            }
        }

        return found;
    }

    // Walks the path below the root and takes each name as the folder lists it, since an update
    // keeps the spellings that were installed and iOS tells letter case apart. A link ends the
    // walk.
    private static string? OnDisk(string root, string path)
    {
        var parts = path.Split('/');
        var current = root;
        for (var i = 0; i < parts.Length; i++)
        {
            if (!Directory.Exists(current))
            {
                return null;
            }

            var names = Directory.EnumerateFileSystemEntries(current)
                .Select(Path.GetFileName)
                .OfType<string>()
                .Where(name => SteamProgramRule.Fold(name) == SteamProgramRule.Fold(parts[i]))
                .ToList();
            var name = names.Contains(parts[i], StringComparer.Ordinal) ? parts[i] : names.Count == 1 ? names[0] : null;
            if (name is null)
            {
                return null;
            }

            parts[i] = name;
            current = Path.Combine(current, name);
            if (SafeTree.IsLink(current))
            {
                return null;
            }
        }

        return string.Join('/', parts);
    }
}

// The source-generated JSON of facts.json, so that nothing reflects at run time.
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(InstalledSteamFacts))]
internal sealed partial class InstalledSteamFactsJsonContext : JsonSerializerContext;
