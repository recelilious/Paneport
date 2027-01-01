// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;

namespace Paneport.Core.Saves;

// What an export takes of a prefix beside its user folder: the files of the three places, with the
// folders above them and the links, as paths relative to drive C, and the registry entries. Unread is
// how many registry files, keys and values could not be read.
internal sealed record PrefixExtra(IReadOnlyList<PrefixEntry> Entries, byte[]? Registry, int Unread);

// Reads that for one export, without what came with the prefix: what the template in the bundle holds
// (docs/design/save-export.md section 9.6). It only reads.
internal sealed class PrefixExtras(IPrefixFiles files, string? templateFolder, ILog log)
{
    private const string LogSource = nameof(PrefixExtras);
    private const string DriveC = "drive_c";

    // Of C:\windows only what lies directly in it. Nothing below it is taken, and a temporary file there
    // that goes while it is listed would fail the export.
    private static readonly (string Path, bool IsDeep)[] s_places =
        [("users/Public", true), ("ProgramData", true), ("windows", false)];

    private static readonly (string File, string Root)[] s_registries =
        [("user.reg", "HKEY_CURRENT_USER"), ("system.reg", "HKEY_LOCAL_MACHINE")];

    // The template's two registry files, read when the first prefix is.
    private RegistryAdditions?[]? _templates;

    public PrefixExtra Read(string prefixFolder, CancellationToken cancellationToken)
    {
        var kept = new List<PrefixEntry>();
        var folders = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (place, isDeep) in s_places)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (FindFolder(prefixFolder, $"{DriveC}/{place}") is not { } folder)
            {
                continue;
            }

            foreach (var entry in files.List(folder, isDeep))
            {
                var found = entry with { Path = $"{place}/{entry.Path}" };
                if (found.Kind == PrefixEntryKind.Directory || !PrefixSaveRules.TakesFile(found.Path))
                {
                    continue;
                }

                if (found.Kind == PrefixEntryKind.File)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (CameWithPrefix(prefixFolder, found with { Path = $"{DriveC}/{found.Path}" }))
                    {
                        continue;
                    }

                    for (var end = found.Path.LastIndexOf('/'); end > 0; end = found.Path.LastIndexOf('/', end - 1))
                    {
                        folders.Add(found.Path[..end]);
                    }
                }

                kept.Add(found);
            }
        }

        // Without a file there is nothing to copy. With one, a folder stands before what it holds.
        List<PrefixEntry> entries = folders.Count == 0
            ? []
            : [.. kept.Concat(folders.Select(path => new PrefixEntry(path, PrefixEntryKind.Directory)))
                .OrderBy(entry => entry.Path, StringComparer.Ordinal)];
        var registry = Registry(prefixFolder, out var unread);
        return new PrefixExtra(entries, registry, unread);
    }

    // Whether the template has a file at the same path with the same content. The path is relative to
    // the prefix. A template that cannot be read has nothing, so that the export takes too much.
    public bool CameWithPrefix(string prefixFolder, PrefixEntry entry)
    {
        if (templateFolder is null)
        {
            return false;
        }

        var relative = entry.Path.Replace('/', Path.DirectorySeparatorChar);
        var original = Path.Combine(templateFolder, relative);

        // The template first, so that a save is never read for this.
        if (!files.FileExists(original))
        {
            return false;
        }

        byte[] bytes;
        try
        {
            bytes = files.ReadAllBytes(original);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Warn("A file of the template", exception);
            return false;
        }

        return bytes.Length == entry.Length
            && files.ReadAllBytes(Path.Combine(prefixFolder, relative)).AsSpan().SequenceEqual(bytes);
    }

    // A folder below another, or null where a name on the way is missing or is a link, so that an export
    // never leaves a prefix through one.
    public string? FindFolder(string folder, string relative)
    {
        foreach (var name in relative.Split('/'))
        {
            if (!files.ListFolders(folder).Contains(name, StringComparer.Ordinal))
            {
                return null;
            }

            folder = Path.Combine(folder, name);
        }

        return folder;
    }

    private byte[]? Registry(string prefixFolder, out int unread)
    {
        _templates ??= [.. s_registries.Select(registry => Template(registry.File))];
        var parts = new List<RegistryPart>();
        var lost = 0;
        for (var index = 0; index < s_registries.Length; index++)
        {
            var (file, root) = s_registries[index];
            var installed = Installed(Path.Combine(prefixFolder, file), out var isUnreadable);
            lost += isUnreadable ? 1 : 0;
            parts.Add(new RegistryPart(root, installed, _templates[index]));
        }

        var bytes = RegistryFile.Write(parts, out unread);
        unread += lost;
        return bytes;
    }

    // A registry file of a prefix, or null where there is none or where it cannot be read, which
    // isUnreadable tells apart.
    private RegistryAdditions? Installed(string path, out bool isUnreadable)
    {
        isUnreadable = false;
        try
        {
            if (!SafeTree.IsLink(path))
            {
                if (!files.FileExists(path))
                {
                    return null;
                }

                if (RegistryAdditions.TryRead(files.ReadAllBytes(path)) is { } registry)
                {
                    return registry;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Warn("A registry file", exception);
        }

        // A link, a file that is not in Wine's form or one that could not be opened.
        isUnreadable = true;
        return null;
    }

    private RegistryAdditions? Template(string file)
    {
        if (templateFolder is null)
        {
            return null;
        }

        var path = Path.Combine(templateFolder, file);
        try
        {
            return files.FileExists(path) ? RegistryAdditions.TryRead(files.ReadAllBytes(path)) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Warn("A registry file of the template", exception);
            return null;
        }
    }

    private void Warn(string what, Exception exception) =>
        log.Write(LogLevel.Warning, LogSource, $"{what} could not be read: {exception.GetType().Name}.");
}
