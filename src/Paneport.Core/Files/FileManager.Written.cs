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
            WrittenFiles written;
            try
            {
                written = place.Kind == FilePlaceKind.SteamTitle
                    ? await WrittenInSteamTitleAsync(place, nothing, cancellationToken).ConfigureAwait(false)
                    : await WrittenInAddedTitleAsync(place, nothing, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A title that cannot be looked at keeps none of the others from being listed.
                _options.Log.Write(
                    LogLevel.Warning,
                    LogSource,
                    $"Looking at what a game wrote failed with {exception.GetType().Name}.");
                written = nothing with { IsUnknown = true };
            }

            if (written.IsUnknown || written.LargeFilesChanged > 0
                || written.Entries.Any(entry => entry.Kind == PrefixEntryKind.File))
            {
                found.Add(written);
            }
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
    // names them gives.
    private async Task<WrittenFiles> WrittenInSteamTitleAsync(
        FilePlace place, WrittenFiles nothing, CancellationToken cancellationToken)
    {
        // By the key of a path, what each manifest that names it wants there; none for a link.
        var named = new Dictionary<string, List<(InstallPlan Plan, PlannedFile File)>>(StringComparer.Ordinal);
        var refused = false;
        var read = await ReadManifestsAsync(place, expect, cancellationToken).ConfigureAwait(false);
        if (!read.Known || refused)
        {
            return nothing with { IsUnknown = true };
        }

        var large = 0;
        var buffer = new byte[SmallFileBytes];
        var entries = Walk(place.Root, isWritten, cancellationToken);
        return nothing with { Entries = entries, LargeFilesChanged = large };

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

        bool isWritten(DiskEntry entry, string relative, string key)
        {
            if (!named.TryGetValue(key, out var wanted))
            {
                return true;
            }

            if (PlaceRules.IsProgramFile(key))
            {
                return false;
            }

            var ofThisSize = wanted.Where(one => one.File.Size == entry.Size).ToList();
            if (entry.Size > SmallFileBytes)
            {
                // While an update is put in place, its files are there already, with newer times.
                if (ofThisSize.Count == 0
                    || (!read.IsCommitting && entry.Modified - read.LastUpdated >= s_afterAnUpdate))
                {
                    large++;
                }

                return false;
            }

            foreach (var (plan, file) in ofThisSize)
            {
                var bytes = 0L;
                var verdict = ProgramFilesCheck.CompareContent(
                    place.Root, relative, file, plan, buffer, ref bytes, cancellationToken);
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

    // The files of a title's folder that the table of names lets through, that isWritten takes and that
    // are no Windows program, each after the folders above it; and the links, which nothing follows.
    // isWritten gets the entry, its path below the folder and that path's key. Of Valve's client only
    // what lies in its folder of games is looked at, also where the client is the title's folder.
    private static List<PrefixEntry> Walk(
        string root, Func<DiskEntry, string, string, bool> isWritten, CancellationToken cancellationToken)
    {
        var rules = new PlaceRules(isDriveC: false);
        var entries = new List<PrefixEntry>();

        // The folders down to where the walk is, and how many of them the entries hold already.
        var above = new List<string>();
        var listed = 0;
        visit(root, [], besideRenPy: false, way: []);
        return entries;

        // way names the only folders that are gone into from here on, one below the other, where it holds any.
        void visit(string folder, string[] keys, bool besideRenPy, string[] way)
        {
            var found = DiskEntry.Read(folder);
            if (way.Length == 0 && WrittenRules.IsValveClient(
                [.. found.Where(entry => !entry.IsFolder).Select(entry => PlaceRules.Key(entry.Name))]))
            {
                way = WrittenRules.WayToClientGames;
            }

            // It stands beside the folders of this one.
            var holdsRenPy = found.Any(entry => entry.IsFolder && !rules.IsLink(entry)
                && WrittenRules.IsRenPyFolder(PlaceRules.Key(entry.Name)));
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
                        visit(entry.FullPath, path, holdsRenPy, way.Length > 0 ? way[1..] : way);
                    }
                    catch (DirectoryNotFoundException) when (!Directory.Exists(entry.FullPath))
                    {
                        // A game took it away meanwhile.
                    }

                    above.RemoveRange(depth, above.Count - depth);
                    listed = Math.Min(listed, depth);
                }
                else if (!WrittenRules.IsFileOut(path) && isTaken(entry, relative, string.Join('/', path)))
                {
                    for (; listed < above.Count; listed++)
                    {
                        entries.Add(new PrefixEntry(above[listed], PrefixEntryKind.Directory));
                    }

                    entries.Add(new PrefixEntry(relative, PrefixEntryKind.File, Length: entry.Size));
                }
            }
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
