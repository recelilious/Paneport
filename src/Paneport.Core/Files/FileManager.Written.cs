// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Paneport.Core.Saves;
using Paneport.Core.Texts;

namespace Paneport.Core.Files;

// What the games wrote into their own folders, which the export of the saves copies (C-0004 section 4;
// docs/design/save-export.md section 9.2). It is part of the file manager, so that both say the same of
// whose a file is. It only reads.
public sealed partial class FileManager
{
    // A file of Steam's up to this size is held against the manifests, here and by the commit of an
    // update. A larger one is never opened.
    internal const int SmallFileBytes = 1024 * 1024;

    // An app manifest keeps the time of the last update in whole seconds, and the files of the update
    // itself were written within that second or before it.
    private static readonly TimeSpan s_afterAnUpdate = TimeSpan.FromSeconds(1);

    /// <inheritdoc/>
    public Task<IReadOnlyList<WrittenFiles>> ListWrittenAsync(
        TitleId? title, CancellationToken cancellationToken) =>
        LookAsync(
            "Listing what the games wrote",
            () => ReadWrittenAsync(title, cancellationToken),
            cancellationToken);

    private async Task<IReadOnlyList<WrittenFiles>> ReadWrittenAsync(
        TitleId? title, CancellationToken cancellationToken)
    {
        var unreadable = new List<uint>();
        var places = await ReadPlacesAsync(unreadable, cancellationToken).ConfigureAwait(false);
        var found = new List<WrittenFiles>();
        foreach (var place in places.Where(place =>
            place.Kind is FilePlaceKind.SteamTitle or FilePlaceKind.AddedTitle && IsOf(place, title)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var nothing = new WrittenFiles(
                title ?? place.Title ?? TitleId.Steam(place.AppIds[0]), place.Name, place.Root, []);
            IReadOnlyList<WrittenFiles> written;
            try
            {
                written = place.Kind == FilePlaceKind.SteamTitle
                    ? await WrittenInSteamTitleAsync(place, nothing, cancellationToken).ConfigureAwait(false)
                    : [await WrittenInAddedTitleAsync(place, nothing, cancellationToken).ConfigureAwait(false)];
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A title that cannot be looked at keeps none of the others from being listed.
                _options.Log.Write(
                    LogLevel.Warning,
                    LogSource,
                    $"Looking at what a game wrote failed with {exception.GetType().Name}.");
                written = [nothing with { IsUnknown = true }];
            }

            found.AddRange(written.Where(one => one.IsUnknown || one.LargeFilesChanged > 0
                || one.Entries.Any(entry => entry.Kind == PrefixEntryKind.File)));
        }

        // Nothing says which folder such a title has, so nothing of one is taken for it, and it is named.
        found.AddRange(unreadable
            .Where(appId => title is null || title.SteamAppId == appId)
            .Select(appId => new WrittenFiles(TitleId.Steam(appId), LibraryTexts.UnnamedApp(appId), string.Empty, [])
            {
                IsUnknown = true,
            }));
        return found;
    }

    private static bool IsOf(FilePlace place, TitleId? title) =>
        title is null
        || (title.SteamAppId is { } appId ? place.AppIds.Contains(appId) : title == place.Title);

    // Of a Steam title: what no manifest names, and the small files that are not what a manifest that
    // names them gives. First of its folder, then of what was put aside from it, for each app.
    private async Task<IReadOnlyList<WrittenFiles>> WrittenInSteamTitleAsync(
        FilePlace place, WrittenFiles nothing, CancellationToken cancellationToken)
    {
        // By the key of a path, what each manifest that names it wants there; none for a link.
        var named = new Dictionary<string, List<(InstallPlan Plan, PlannedFile File)>>(StringComparer.Ordinal);
        var refused = false;
        var read = await ReadManifestsAsync(place, expect, cancellationToken).ConfigureAwait(false);
        if (!read.Known || refused)
        {
            return [nothing with { IsUnknown = true }];
        }

        var large = 0;
        var buffer = new byte[SmallFileBytes];
        var entries = Walk(place.Root, isWritten, cancellationToken);
        var found = new List<WrittenFiles> { nothing with { Entries = entries, LargeFilesChanged = large } };

        var folderName = PlaceRules.Key(Path.GetFileName(place.Root));

        // Whether a <n>/ of kept/ holds one file and no more, which is asked once for each.
        var single = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var appId in place.AppIds)
        {
            var kept = _library.KeptOf(appId);
            if (!IsOwnFolder(kept))
            {
                continue;
            }

            large = 0;
            var aside = nothing with { Folder = kept, IsPutAside = true };
            try
            {
                var taken = Walk(
                    kept,
                    (entry, relative, key) => isWrittenAside(kept, entry, relative, key),
                    cancellationToken,
                    laidOutAs: place.Root);
                found.Add(aside with { Entries = taken, LargeFilesChanged = large });
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // What was found in the title's own folder is as good as without this one.
                _options.Log.Write(
                    LogLevel.Warning,
                    LogSource,
                    $"Looking at what was put aside failed with {exception.GetType().Name}.");
                found.Add(aside with { IsUnknown = true });
            }
        }

        return found;

        // Each manifest gets a plan of its own. One plan over several would keep only what the last one
        // says of a file, and either content is Steam's.
        void expect(DepotManifestData data)
        {
            foreach (var key in NamedBy(data))
            {
                _ = named.TryAdd(key, []);
            }

            try
            {
                var plan = InstallPlan.Create([data], null);
                foreach (var file in plan.Files)
                {
                    var key = KeyOf(file.Path);
                    if (!named.TryGetValue(key, out var wanted))
                    {
                        named.Add(key, wanted = []);
                    }

                    wanted.Add((plan, file));
                }
            }
            catch (DownloadRefusedException exception)
            {
                _options.Log.Write(
                    LogLevel.Warning,
                    LogSource,
                    $"A manifest gives no plan: {exception.GetType().Name}.");
                refused = true;
            }
        }

        // While an update is put in place, its files are there already, with newer times.
        bool isWritten(DiskEntry entry, string relative, string key) =>
            !named.TryGetValue(key, out var wanted)
            || isChanged(
                place.Root,
                entry,
                relative,
                key,
                wanted,
                !read.IsCommitting && entry.Modified - read.LastUpdated >= s_afterAnUpdate);

        // Each <n>/ of kept/ is laid out like the title's folder. Builds before that put a whole title's
        // folder at <n>/<its name>/.
        bool isWrittenAside(string kept, DiskEntry entry, string relative, string key)
        {
            var below = key[(key.IndexOf('/', StringComparison.Ordinal) + 1)..];
            if (!named.TryGetValue(below, out var wanted)
                && below.StartsWith(folderName + "/", StringComparison.Ordinal))
            {
                _ = named.TryGetValue(below[(folderName.Length + 1)..], out wanted);
            }

            if (wanted is null)
            {
                // Among others, a large file that no manifest names may be data of another build of the game.
                if (entry.Size <= SmallFileBytes || isAlone(kept, relative))
                {
                    return true;
                }

                if (!PlaceRules.IsProgramFile(key))
                {
                    large++;
                }

                return false;
            }

            // A file that was put aside by itself differed from the one that took its place.
            return isChanged(
                kept, entry, relative, key, wanted, looksChanged: entry.Size > SmallFileBytes && isAlone(kept, relative));
        }

        bool isAlone(string kept, string relative)
        {
            var end = relative.IndexOf('/', StringComparison.Ordinal);
            if (end < 0)
            {
                return true;
            }

            var slot = Path.Combine(kept, relative[..end]);
            if (!single.TryGetValue(slot, out var alone))
            {
                single.Add(slot, alone = HoldsOneFile(slot, cancellationToken));
            }

            return alone;
        }

        // Of a file that a manifest names: whether it is small and holds what no manifest gives for it.
        // A larger one is counted where its size or looksChanged says that it changed.
        bool isChanged(
            string root,
            DiskEntry entry,
            string relative,
            string key,
            List<(InstallPlan Plan, PlannedFile File)> wanted,
            bool looksChanged)
        {
            if (PlaceRules.IsProgramFile(key))
            {
                return false;
            }

            var ofThisSize = wanted.Where(one => one.File.Size == entry.Size).ToList();
            if (entry.Size > SmallFileBytes)
            {
                if (ofThisSize.Count == 0 || looksChanged)
                {
                    large++;
                }

                return false;
            }

            foreach (var (plan, file) in ofThisSize)
            {
                var bytes = 0L;
                var verdict = ProgramFilesCheck.CompareContent(
                    root, relative, file, plan, buffer, ref bytes, cancellationToken);
                if (verdict is ProgramFilesVerdict.Same or ProgramFilesVerdict.Link)
                {
                    return false;
                }

                if (verdict == ProgramFilesVerdict.Unreadable)
                {
                    // It throws for a file that is gone, which is no failure to read it.
                    _ = File.GetAttributes(entry.FullPath);
                    throw new IOException("A file could not be read.");
                }
            }

            return true;
        }
    }

    // Of a title that was added: what was written after the title came onto the phone.
    private async Task<WrittenFiles> WrittenInAddedTitleAsync(
        FilePlace place, WrittenFiles nothing, CancellationToken cancellationToken)
    {
        var use = default(LastUse);
        if (_options.LastUsed is { } uses)
        {
            await uses.LoadAsync(cancellationToken).ConfigureAwait(false);
            use = uses.Snapshot.GetValueOrDefault(place.Title!);
        }

        if (use.Arrived is not { } came)
        {
            return nothing with { IsUnknown = true };
        }

        return nothing with
        {
            Entries = Walk(place.Root, (entry, _, _) => entry.Modified > came.UtcDateTime, cancellationToken),

            // A time of arrival that is still to come, or that lies after a play, may be that of a clock
            // that was ahead. What was written before it may be the game's too, so the title is named.
            IsUnknown = use.ArrivedIsUncertain || came > _options.Time.GetUtcNow(),
        };
    }

    // Whether there is one file in a folder and the folders below it. It follows no link.
    private static bool HoldsOneFile(string folder, CancellationToken cancellationToken)
    {
        var rules = new PlaceRules(isDriveC: false);
        var files = 0;
        var folders = new Stack<string>([folder]);
        while (files < 2 && folders.TryPop(out var next))
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var entry in DiskEntry.Read(next).Where(entry => !rules.IsLink(entry)))
            {
                if (entry.IsFolder)
                {
                    folders.Push(entry.FullPath);
                }
                else
                {
                    files++;
                }
            }
        }

        return files == 1;
    }

    // The files of a title's folder that the table of names lets through, that isWritten takes and that
    // are no Windows program, each after the folders above it; and the links, which nothing follows.
    // isWritten gets the entry, its path below the folder and that path's key. Of Valve's client only
    // what lies in its folder of games is looked at, also where the client is the title's folder.
    // For kept/, laidOutAs is the title's folder, after which each folder of root is laid out: what
    // stands there beside a file counts for the rules as if it stood beside the put-aside one.
    private static List<PrefixEntry> Walk(
        string root,
        Func<DiskEntry, string, string, bool> isWritten,
        CancellationToken cancellationToken,
        string? laidOutAs = null)
    {
        var rules = new PlaceRules(isDriveC: false);
        var entries = new List<PrefixEntry>();

        // The folders down to where the walk is, and how many of them the entries hold already.
        var above = new List<string>();
        var listed = 0;

        // What the folders of laidOutAs hold, each read once: many folders of root are laid out after one.
        var twins = new Dictionary<string, Twin>(StringComparer.Ordinal);
        visit(root, [], besideRenPy: false, way: [], twin: null);
        return entries;

        // way names the only folders that are gone into from here on, one below the other, where it holds any.
        void visit(string folder, string[] keys, bool besideRenPy, string[] way, string? twin)
        {
            var found = DiskEntry.Read(folder);
            var there = twin is null ? null : twinAt(twin);
            if (way.Length == 0 && WrittenRules.IsValveClient(
                [.. found.Where(entry => !entry.IsFolder).Select(entry => PlaceRules.Key(entry.Name)), .. there?.Files ?? []]))
            {
                way = WrittenRules.WayToClientGames;
            }

            // It stands beside the folders of this one.
            var holdsRenPy = found.Any(entry => entry.IsFolder && !rules.IsLink(entry)
                && WrittenRules.IsRenPyFolder(PlaceRules.Key(entry.Name)))
                || there?.Folders.Keys.Any(WrittenRules.IsRenPyFolder) == true;
            foreach (var entry in found)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string[] path = [.. keys, PlaceRules.Key(entry.Name)];
                if (way.Length > 0 && !(entry.IsFolder && !rules.IsLink(entry) && path[^1] == way[0]))
                {
                    continue;
                }

                var relative = above.Count == 0 ? entry.Name : above[^1] + "/" + entry.Name;
                if (rules.IsLink(entry))
                {
                    entries.Add(new PrefixEntry(relative, PrefixEntryKind.Symlink));
                }
                else if (entry.IsFolder)
                {
                    if (WrittenRules.IsFolderOut(path, besideRenPy))
                    {
                        continue;
                    }

                    var depth = above.Count;
                    above.Add(relative);
                    try
                    {
                        var next = keys.Length == 0 ? laidOutAs : there?.Folders.GetValueOrDefault(path[^1]);
                        visit(entry.FullPath, path, holdsRenPy, way.Length > 0 ? way[1..] : way, next);
                    }
                    catch (DirectoryNotFoundException) when (!Directory.Exists(entry.FullPath))
                    {
                        // A game took it away meanwhile.
                    }

                    above.RemoveRange(depth, above.Count - depth);
                    listed = Math.Min(listed, depth);
                }
                else if (!WrittenRules.IsFileOut(path, mayLackFolder: laidOutAs is not null && path.Length == 2)
                    && isTaken(entry, relative, string.Join('/', path)))
                {
                    for (; listed < above.Count; listed++)
                    {
                        entries.Add(new PrefixEntry(above[listed], PrefixEntryKind.Directory));
                    }

                    entries.Add(new PrefixEntry(relative, PrefixEntryKind.File, Length: entry.Size));
                }
            }
        }

        Twin twinAt(string folder)
        {
            if (!twins.TryGetValue(folder, out var twin))
            {
                twin = new Twin([], new Dictionary<string, string>(StringComparer.Ordinal));
                foreach (var entry in Directory.Exists(folder) ? DiskEntry.Read(folder) : [])
                {
                    var key = PlaceRules.Key(entry.Name);
                    if (!entry.IsFolder)
                    {
                        twin.Files.Add(key);
                    }
                    else if (!rules.IsLink(entry))
                    {
                        _ = twin.Folders.TryAdd(key, entry.FullPath);
                    }
                }

                twins.Add(folder, twin);
            }

            return twin;
        }

        bool isTaken(DiskEntry entry, string relative, string key)
        {
            try
            {
                return isWritten(entry, relative, key) && !BeginsAsProgram(entry.FullPath);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                // A game took it away meanwhile.
                return false;
            }
        }
    }

    // What a folder holds: the keys of its files, and the paths of its folders by their keys, without links.
    private sealed record Twin(List<string> Files, Dictionary<string, string> Folders);

    // Whether a file begins with "MZ", as every Windows program does, under whatever name. A running game
    // may have it open to write.
    private static bool BeginsAsProgram(string path)
    {
        using var file = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Span<byte> start = stackalloc byte[2];
        return file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length
            && start.SequenceEqual("MZ"u8);
    }
}
