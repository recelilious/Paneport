// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Downloads;
using Paneport.Core.Texts;

namespace Paneport.Core.Files;

// What each work would do. Nothing here writes: a plan and a run both look at the disk through this,
// so that a run checks everything that the plan checked.
public sealed partial class FileManager
{
    /// <summary>Plans a new folder.</summary>
    /// <param name="folder">The folder that gets it.</param>
    /// <param name="name">Its name, or null for the first free one of "New folder".</param>
    /// <param name="cancellationToken">Cancels the planning.</param>
    /// <returns>The plan.</returns>
    public Task<FilePlan> PlanNewFolderAsync(FileLocation folder, string? name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return PlanAsync(new FileRequest(FileWork.NewFolder, [], folder, name), cancellationToken);
    }

    /// <summary>Plans a new name for an entry.</summary>
    /// <param name="item">The entry.</param>
    /// <param name="name">The new name.</param>
    /// <param name="cancellationToken">Cancels the planning.</param>
    /// <returns>The plan.</returns>
    public Task<FilePlan> PlanRenameAsync(FileLocation item, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(name);
        return PlanAsync(new FileRequest(FileWork.Rename, [item], null, name), cancellationToken);
    }

    /// <summary>Plans a copy of entries of one folder into a folder.</summary>
    /// <param name="items">The entries. A place itself stands for what it holds.</param>
    /// <param name="target">The folder.</param>
    /// <param name="cancellationToken">Cancels the planning.</param>
    /// <returns>The plan.</returns>
    public Task<FilePlan> PlanCopyAsync(
        IReadOnlyList<FileLocation> items, FileLocation target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        return PlanAsync(new FileRequest(FileWork.Copy, OfOneFolder(items), target, null), cancellationToken);
    }

    /// <summary>Plans a move of entries of one folder into a folder.</summary>
    /// <param name="items">The entries.</param>
    /// <param name="target">The folder.</param>
    /// <param name="cancellationToken">Cancels the planning.</param>
    /// <returns>The plan.</returns>
    public Task<FilePlan> PlanMoveAsync(
        IReadOnlyList<FileLocation> items, FileLocation target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        return PlanAsync(new FileRequest(FileWork.Move, OfOneFolder(items), target, null), cancellationToken);
    }

    /// <summary>Plans the deletion of entries of one folder, which is final.</summary>
    /// <param name="items">The entries.</param>
    /// <param name="cancellationToken">Cancels the planning.</param>
    /// <returns>The plan.</returns>
    public Task<FilePlan> PlanDeleteAsync(IReadOnlyList<FileLocation> items, CancellationToken cancellationToken) =>
        PlanAsync(new FileRequest(FileWork.Delete, OfOneFolder(items), null, null), cancellationToken);

    /// <summary>Plans an import of files and folders from outside the app, which are copied.</summary>
    /// <param name="paths">Their full paths.</param>
    /// <param name="target">The folder that gets them.</param>
    /// <param name="cancellationToken">Cancels the planning.</param>
    /// <returns>The plan.</returns>
    public Task<FilePlan> PlanImportAsync(
        IReadOnlyList<string> paths, FileLocation target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfZero(paths.Count);
        return PlanAsync(new FileRequest(FileWork.Import, [], target, null) { Outside = [.. paths] }, cancellationToken);
    }

    /// <summary>Plans to share entries of one folder. Running it gives the paths to hand to iOS.</summary>
    /// <param name="items">The entries.</param>
    /// <param name="cancellationToken">Cancels the planning.</param>
    /// <returns>The plan.</returns>
    public Task<FilePlan> PlanShareAsync(IReadOnlyList<FileLocation> items, CancellationToken cancellationToken) =>
        PlanAsync(new FileRequest(FileWork.Share, OfOneFolder(items), null, null), cancellationToken);

    /// <summary>Plans to unpack a zip archive into a new folder beside it.</summary>
    /// <param name="archive">The archive.</param>
    /// <param name="programLanguage">
    /// The language of the user's programs, such as <c>zh-CN</c>, whose code page reads names that are
    /// not UTF-8; null for none. Where it tells no code page, the language of the phone does.
    /// </param>
    /// <param name="cancellationToken">Cancels the planning.</param>
    /// <returns>The plan.</returns>
    public Task<FilePlan> PlanUnzipAsync(FileLocation archive, string? programLanguage, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(archive);

        // A language of the programs that has no code page of its own, such as an English that the user chose
        // on a Chinese phone, says nothing about where an archive comes from.
        var language = ZipContents.CodePageOf(programLanguage) is null ? _options.PhoneLanguage : programLanguage;
        return PlanAsync(new FileRequest(FileWork.Unzip, [archive], null, null) { Language = language }, cancellationToken);
    }

    // Several entries of one work lie in one folder, so none of them holds another.
    private static List<FileLocation> OfOneFolder(IReadOnlyList<FileLocation> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var distinct = items.Distinct().ToList();
        if (distinct.Count == 0
            || distinct.Any(item => item.Place.Id != distinct[0].Place.Id || ParentOf(item.Path) != ParentOf(distinct[0].Path)))
        {
            throw new ArgumentException("The entries must lie in one folder.", nameof(items));
        }

        return distinct;
    }

    private static string ParentOf(string path) => path[..Math.Max(path.LastIndexOf('/'), 0)];

    // "name 2.ext", "name 3.ext" and so on: the first that is free.
    internal static string FreeName(string name, bool isFolder, HashSet<string> taken)
    {
        var extension = isFolder ? string.Empty : Path.GetExtension(name);
        if (extension.Length == name.Length)
        {
            extension = string.Empty;
        }

        var stem = name[..^extension.Length];
        var candidate = name;
        for (var number = 2; taken.Contains(PlaceRules.Key(candidate)); number++)
        {
            candidate = string.Create(CultureInfo.InvariantCulture, $"{stem} {number}{extension}");
        }

        return candidate;
    }

    internal static HashSet<string> NamesIn(string folder) =>
        new(DiskEntry.Read(folder).Select(entry => PlaceRules.Key(entry.Name)), StringComparer.Ordinal);

    private static string AllowedFreeName(string name, bool isFolder, HashSet<string> taken)
    {
        var free = FreeName(name, isFolder, taken);
        return InstallPath.IsFolderName(free) ? free : throw new FileRefusedException(FileProblem.BadName);
    }

    private Task<FilePlan> PlanAsync(FileRequest request, CancellationToken cancellationToken) =>
        Task.Run(
            async () =>
            {
                await RecoverAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
                var (keep, keepRefusal) = await TryAnalyzeAsync(request, FileAnswer.KeepBoth, cancellationToken).ConfigureAwait(false);
                var (replace, replaceRefusal) = await TryAnalyzeAsync(request, FileAnswer.Replace, cancellationToken).ConfigureAwait(false);
                var refusal = keep is null && replace is null ? keepRefusal : null;
                return new FilePlan(request, refusal, replace, keep)
                {
                    ReplaceRefusal = replaceRefusal,
                    KeepBothRefusal = keepRefusal,
                };
            },
            cancellationToken);

    private async Task<(Layout? Layout, FileRefusal? Refusal)> TryAnalyzeAsync(
        FileRequest request, FileAnswer answer, CancellationToken cancellationToken)
    {
        try
        {
            return (await AnalyzeAsync(request, answer, cancellationToken).ConfigureAwait(false), null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return (null, Refusal(exception));
        }
    }

    private async Task<Layout> AnalyzeAsync(FileRequest request, FileAnswer answer, CancellationToken cancellationToken)
    {
        var places = await ReadPlacesAsync(cancellationToken).ConfigureAwait(false);
        var sources = new List<Source>();
        var rulesRead = new Dictionary<string, PlaceRules>(StringComparer.Ordinal);
        foreach (var item in request.Items)
        {
            var found = await FindAsync(places, item, cancellationToken, rulesRead).ConfigureAwait(false);
            if (found.Path.Length > 0)
            {
                sources.Add(SourceOf(found, found.Entry, found.Path, cancellationToken));
            }
            else if (request.Work == FileWork.Copy)
            {
                // Of a place as a whole, its content is copied.
                foreach (var entry in DiskEntry.Read(found.Entry.FullPath))
                {
                    string[] path = [PlaceRules.Key(entry.Name)];
                    if (!found.Rules.IsLink(entry) && !found.Rules.IsHidden(path))
                    {
                        sources.Add(SourceOf(found, entry, path, cancellationToken));
                    }
                }
            }
            else
            {
                throw new FileRefusedException(FileProblem.PlaceItself);
            }
        }

        foreach (var path in request.Outside.Distinct(StringComparer.Ordinal))
        {
            sources.Add(SourceOutside(path, cancellationToken));
        }

        var layout = new Layout();
        if (request.Work is FileWork.Rename or FileWork.Move or FileWork.Delete)
        {
            foreach (var source in sources)
            {
                CheckRemovable(source, layout);
            }
        }

        switch (request.Work)
        {
            case FileWork.Share:
                Share(sources, layout);
                break;
            case FileWork.Unzip:
                var parent = request.Items[0] with { Path = ParentOf(request.Items[0].Path) };
                var beside = await FindAsync(places, parent, cancellationToken).ConfigureAwait(false);
                CheckChangeable(beside.Location.Place);
                layout.Changed.Add(beside.Location.Place);
                Unzip(sources[0], beside, request.Language, layout);
                break;
            case FileWork.Delete:
                Delete(sources, layout);
                break;
            case FileWork.Rename:
                Rename(sources[0], request.Name!, layout);
                break;
            default:
                var target = await FindAsync(places, request.Target!, cancellationToken).ConfigureAwait(false);
                if (!target.Entry.IsFolder)
                {
                    throw new FileRefusedException(FileProblem.NotThere);
                }

                CheckChangeable(target.Location.Place);
                layout.Changed.Add(target.Location.Place);
                if (request.Work == FileWork.NewFolder)
                {
                    NewFolder(target, request.Name, layout);
                }
                else
                {
                    Into(sources, target, request.Work, answer, layout);
                }

                break;
        }

        return layout;
    }

    private static Source SourceOf(Found found, DiskEntry entry, string[] path, CancellationToken cancellationToken) =>
        new(FileNode.Of(entry, path, found.Rules, cancellationToken), found.Location.Place, found.Rules);

    // The result of an archive is one new folder beside it: its one top folder, or one named after it.
    private static void Unzip(Source source, Found folder, string? language, Layout layout)
    {
        var archive = source.Node;
        if (archive.IsFolder)
        {
            throw new FileRefusedException(FileProblem.NotArchive);
        }

        using var contents = ZipContents.Open(archive.FullPath, language);
        var top = contents.TopFolder;
        var wanted = top ?? Path.GetFileNameWithoutExtension(archive.Name).TrimEnd('.', ' ');
        if (!InstallPath.IsFolderName(wanted))
        {
            throw new FileRefusedException(FileProblem.BadName);
        }

        var rules = folder.Rules;
        if (rules.IsHidden([.. folder.Path, PlaceRules.Key(wanted)]))
        {
            throw new FileRefusedException(FileProblem.Reserved);
        }

        var name = AllowedFreeName(wanted, isFolder: true, NamesIn(folder.Entry.FullPath));
        string[] root = [.. folder.Path, PlaceRules.Key(name)];
        foreach (var item in contents.Items)
        {
            // Every folder on the way is checked too, which may have no entry of its own.
            string[] path = [.. root, .. item.Parts.Skip(top is null ? 0 : 1).Select(PlaceRules.Key)];
            if (item.File is not null)
            {
                CheckConnection(path, rules);
            }

            for (var length = root.Length; length <= path.Length; length++)
            {
                if (rules.IsHidden(path[..length]))
                {
                    throw new FileRefusedException(FileProblem.Reserved);
                }

                if (rules.IsSteamProgram(path[..length]))
                {
                    throw new FileRefusedException(FileProblem.SteamProgram);
                }
            }
        }

        if (rules.IsSteamProgram(root))
        {
            throw new FileRefusedException(FileProblem.SteamProgram);
        }

        layout.Files = contents.Files;
        layout.Bytes = contents.Bytes;
        layout.Steps.Add(new Step(0, string.Empty, archive.FullPath, Path.Combine(folder.Entry.FullPath, name), null));
    }

    // A file or folder outside the app. Nothing of the app's own comes in by this way: it would pass by
    // the rules of the places.
    private Source SourceOutside(string path, CancellationToken cancellationToken)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (SafeTree.IsLink(full) || !(File.Exists(full) || Directory.Exists(full)))
        {
            throw new FileRefusedException(IsInTheCloud(full) ? FileProblem.NotDownloaded : FileProblem.NotThere);
        }

        var real = RealPath(full);
        var app = RealPath(_container);
        if (IsInside(real, app) || IsInside(app, real))
        {
            throw new FileRefusedException(FileProblem.InsideApp);
        }

        var isFolder = Directory.Exists(full);
        var name = Path.GetFileName(full);
        var entry = new DiskEntry(name, full, isFolder, false, isFolder ? 0 : new FileInfo(full).Length, default);
        var rules = new PlaceRules(isDriveC: false) { WineWrites = false };
        var node = FileNode.Of(entry, [PlaceRules.Key(name)], rules, cancellationToken);
        return node.All().Any(below => !below.IsFolder && IsStandIn(below.Name))
            ? throw new FileRefusedException(FileProblem.NotDownloaded)
            : new Source(node, null, rules);
    }

    // iOS keeps ".name.icloud" in the place of a file that is only in the cloud.
    private static bool IsStandIn(string name) =>
        name.Length > 0 && name[0] == '.' && name.EndsWith(".icloud", StringComparison.OrdinalIgnoreCase);

    private static bool IsInTheCloud(string path) =>
        File.Exists(Path.Combine(Path.GetDirectoryName(path) ?? path, "." + Path.GetFileName(path) + ".icloud"));

    // The path with every link on the way followed, so that no link hides where it leads.
    private static string RealPath(string path)
    {
        var real = Path.GetPathRoot(path)!;
        foreach (var part in path[real.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            real = Path.Combine(real, part);
            if (Directory.Exists(real) && new DirectoryInfo(real).ResolveLinkTarget(returnFinalTarget: true) is { } target)
            {
                real = RealPath(Path.TrimEndingDirectorySeparator(target.FullName));
            }
        }

        return real;
    }

    private static void Share(List<Source> sources, Layout layout)
    {
        foreach (var (node, _, rules) in sources)
        {
            var files = node.All().Where(below => !below.IsFolder).ToList();
            var shared = files.Where(below => !rules.IsSteamFile(below.Path)).ToList();
            var held = shared.Count < files.Count;
            if (!node.IsFolder && held)
            {
                throw new FileRefusedException(FileProblem.SteamNotShared);
            }

            if (held && shared.Count == 0)
            {
                throw new FileRefusedException(FileProblem.NothingToShare);
            }

            var copy = node.IsFolder && (held || node.LeftOut);
            layout.Shares.Add(new Shared(node, rules, copy));
            layout.StaysOut += files.Count - shared.Count;
            layout.Files += shared.Count;
            layout.Bytes += copy ? shared.Sum(file => file.Size) : 0;
        }
    }

    private void CheckChangeable(FilePlace place)
    {
        if (Unchangeable(place) is { } refusal)
        {
            throw new FileRefusedException(refusal);
        }
    }

    // Whether an entry may leave where it is, and what the user has to be told before it does.
    private void CheckRemovable(Source source, Layout layout)
    {
        var (node, place, rules) = source;
        CheckChangeable(place!);
        if (rules.IsSteamProgram(node.Path))
        {
            throw new FileRefusedException(FileProblem.SteamProgram);
        }

        if (node.IsFolder && node.HoldsSteamProgram(rules))
        {
            throw new FileRefusedException(FileProblem.HoldsSteamProgram);
        }

        if (node.IsFolder && (rules.IsSystemFolder(node.Path) || rules.IsAboveHidden(node.Path)))
        {
            throw new FileRefusedException(FileProblem.SystemFolder);
        }

        layout.Changed.Add(place!);
        layout.Steam |= node.IsFolder ? node.HoldsSteamFile(rules) : rules.IsSteamFile(node.Path);
        layout.Windows |= node.All().Any(below => rules.IsWindows(below.Path));
    }

    private static void Count(FileNode node, Layout layout)
    {
        foreach (var file in node.All().Where(below => !below.IsFolder))
        {
            layout.Files++;
            layout.Bytes += file.Size;
        }
    }

    private static void Delete(List<Source> sources, Layout layout)
    {
        foreach (var (node, place, _) in sources)
        {
            Count(node, layout);
            layout.Gone.UnionWith(node.All().Where(below => !below.IsFolder)
                .Select(below => place!.Id + "/" + string.Join('/', below.Path)));
            layout.Steps.Add(new Step(0, string.Empty, node.FullPath, string.Empty, null));
        }
    }

    private static void Rename(Source source, string name, Layout layout)
    {
        var (node, _, rules) = source;
        if (!InstallPath.IsFolderName(name))
        {
            throw new FileRefusedException(FileProblem.BadName);
        }

        if (name == node.Name)
        {
            throw new FileRefusedException(FileProblem.AlreadyHere);
        }

        var folder = Path.GetDirectoryName(node.FullPath)!;
        string[] path = [.. node.Path[..^1], PlaceRules.Key(name)];
        // Before the look for the name, so that the answer never says whether Valve's folder is there.
        CheckNewPlace(node, path, rules);
        if (DiskEntry.Read(folder).Any(entry => entry.Name != node.Name && PlaceRules.Key(entry.Name) == path[^1]))
        {
            throw new FileRefusedException(FileProblem.NameTaken);
        }

        Count(node, layout);
        layout.Steps.Add(new Step(0, string.Empty, node.FullPath, Path.Combine(folder, name), null));
    }

    // Nothing may come to lie where Valve keeps its files, or where a manifest wants a program file.
    private static void CheckNewPlace(FileNode node, string[] path, PlaceRules rules)
    {
        foreach (var below in node.All())
        {
            string[] there = [.. path, .. below.Path[node.Path.Length..]];
            if (rules.IsHidden(there))
            {
                throw new FileRefusedException(FileProblem.Reserved);
            }

            if (!below.IsFolder)
            {
                CheckConnection(there, rules);
            }

            if (rules.IsSteamProgram(there))
            {
                throw new FileRefusedException(FileProblem.SteamProgram);
            }
        }
    }

    // Whoever brings one of the files that decide how a game connects to Steam, and whatever it would replace.
    private static void CheckConnection(string[] path, PlaceRules rules)
    {
        if (rules.IsSteamConnection(path))
        {
            throw new FileRefusedException(FileProblem.SteamConnection);
        }
    }

    private static void NewFolder(Found target, string? wanted, Layout layout)
    {
        if (wanted is not null && !InstallPath.IsFolderName(wanted))
        {
            throw new FileRefusedException(FileProblem.BadName);
        }

        var taken = NamesIn(target.Entry.FullPath);
        var name = wanted ?? AllowedFreeName(FileTexts.NewFolder, isFolder: true, taken);
        string[] path = [.. target.Path, PlaceRules.Key(name)];

        // Before the look for the name, so that the answer never says whether Valve's folder is there.
        if (target.Rules.IsHidden(path))
        {
            throw new FileRefusedException(FileProblem.Reserved);
        }

        if (taken.Contains(path[^1]))
        {
            throw new FileRefusedException(FileProblem.NameTaken);
        }

        if (target.Rules.IsSteamProgram(path))
        {
            throw new FileRefusedException(FileProblem.SteamProgram);
        }

        layout.NewFolder = Path.Combine(target.Entry.FullPath, name);
    }

    // Names that a copy or an import brings must be names of Windows, and no two of one folder the same.
    private static void CheckNames(FileNode node)
    {
        foreach (var below in node.All())
        {
            if (!InstallPath.IsFolderName(below.Name))
            {
                throw new FileRefusedException(FileProblem.BadName);
            }

            if (below.Children.DistinctBy(child => child.Path[^1], StringComparer.Ordinal).Count() != below.Children.Count)
            {
                throw new FileRefusedException(FileProblem.SameNames);
            }
        }
    }

    // A copy, a move or an import into a folder.
    private static void Into(List<Source> sources, Found target, FileWork work, FileAnswer answer, Layout layout)
    {
        var folder = target.Entry.FullPath;
        var there = DiskEntry.Read(folder);
        var taken = new HashSet<string>(there.Select(entry => PlaceRules.Key(entry.Name)), StringComparer.Ordinal);
        var brought = new HashSet<string>(StringComparer.Ordinal);
        var moves = work == FileWork.Move;
        foreach (var (node, place, rules) in sources)
        {
            if (node.IsFolder && IsInside(folder, node.FullPath))
            {
                throw new FileRefusedException(FileProblem.IntoItself);
            }

            var here = string.Equals(Path.GetDirectoryName(node.FullPath), folder, StringComparison.Ordinal);
            if (moves && here)
            {
                throw new FileRefusedException(FileProblem.AlreadyHere);
            }

            // Among the places of Windows programs a move takes the names as they are, since a program wrote them.
            if (!moves || (target.Rules.WineWrites && !rules.WineWrites))
            {
                CheckNames(node);
            }

            if (target.Location.Place.Kind is FilePlaceKind.Imported or FilePlaceKind.Exported)
            {
                // Whatever Steam installed stays in the app.
                if (node.All().Any(below => !below.IsFolder && rules.IsSteamFile(below.Path)))
                {
                    throw new FileRefusedException(FileProblem.SteamStays);
                }

                // A move takes the links in a folder along, where a copy leaves them out.
                if (moves && node.LeftOut)
                {
                    throw new FileRefusedException(FileProblem.LinksStay);
                }
            }

            var name = node.Name;
            var key = PlaceRules.Key(name);

            // Also with keep both, which would otherwise say whether Valve's folder is there.
            if (target.Rules.IsHidden([.. target.Path, key]))
            {
                throw new FileRefusedException(FileProblem.Reserved);
            }

            DiskEntry? existing = null;
            if (here || brought.Contains(key))
            {
                // A copy beside itself, and two entries of one name that come together.
                name = AllowedFreeName(name, node.IsFolder, taken);
            }
            else if (taken.Contains(key))
            {
                layout.NamesThere.Add(name);
                if (answer == FileAnswer.Replace)
                {
                    existing = Only(there.Where(entry => PlaceRules.Key(entry.Name) == key));
                }
                else
                {
                    name = AllowedFreeName(name, node.IsFolder, taken);
                }
            }

            taken.Add(PlaceRules.Key(name));
            brought.Add(PlaceRules.Key(name));
            var top = layout.Staged.Count;
            layout.Staged.Add(node);
            Count(node, layout);
            Put(
                new Arrival(node, [.. target.Path, PlaceRules.Key(name)], Path.Combine(folder, name), existing, top, string.Empty),
                target,
                moves,
                layout);
        }

        if (layout.ProgramsInTheWay > 0)
        {
            throw new FileRefusedException(new FileRefusal(FileProblem.ReplacesSteamProgram, layout.ProgramsInTheWay));
        }
    }

    // The one entry that Windows finds under a name, or null. Of two, nothing says which one is meant.
    private static DiskEntry? Only(IEnumerable<DiskEntry> ofOneName)
    {
        var same = ofOneName.Take(2).ToList();
        return same.Count < 2 ? same.FirstOrDefault() : throw new FileRefusedException(FileProblem.SameNames);
    }

    private static bool IsInside(string path, string folder) =>
        string.Equals(path, folder, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    // Puts one entry to its place: in one step where the name is free; a folder into a folder of the
    // same name entry by entry; a file over a file of the same name.
    private static void Put(Arrival arrival, Found target, bool moves, Layout layout)
    {
        var (node, path, to, existing, top, below) = arrival;
        var rules = target.Rules;
        if (rules.IsHidden(path))
        {
            throw new FileRefusedException(FileProblem.Reserved);
        }

        if (existing is null)
        {
            CheckNewPlace(node, path, rules);
            layout.Steps.Add(new Step(top, below, node.FullPath, to, null));
        }
        else if (existing.IsLink)
        {
            throw new FileRefusedException(FileProblem.NameTaken);
        }
        else if (node.IsFolder != existing.IsFolder)
        {
            throw new FileRefusedException(FileProblem.FileAndFolder);
        }
        else if (node.IsFolder)
        {
            // A move must not join a folder into one that holds it: it would move into itself.
            if (moves && IsInside(node.FullPath, existing.FullPath))
            {
                throw new FileRefusedException(FileProblem.IntoItself);
            }

            layout.Joins = true;
            var inside = DiskEntry.Read(existing.FullPath).ToLookup(entry => PlaceRules.Key(entry.Name), StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var child in node.Children)
            {
                // Two names that Windows takes for one would both go to the one place.
                var key = child.Path[^1];
                if (!seen.Add(key))
                {
                    throw new FileRefusedException(FileProblem.SameNames);
                }

                Put(
                    new Arrival(
                        child,
                        [.. path, key],
                        Path.Combine(existing.FullPath, child.Name),
                        Only(inside[key]),
                        top,
                        Path.Combine(below, child.Name)),
                    target,
                    moves,
                    layout);
            }

            if (moves)
            {
                layout.Emptied.Add(node.FullPath);
            }
        }
        else
        {
            CheckConnection(path, rules);
            if (rules.IsSteamProgram(path))
            {
                layout.ProgramsInTheWay++;
            }

            layout.Replaced.Add(target.Location.Place.Id + "/" + string.Join('/', path));
            layout.Steam |= rules.IsSteamFile(path);
            layout.Windows |= rules.IsWindows(path);

            // It gets the name as the file that is there has it, as in Windows, so that whoever looks for that finds it.
            layout.Steps.Add(new Step(top, below, node.FullPath, existing.FullPath, existing.FullPath));
        }
    }

    // An entry with its place's rules.
    private sealed record Source(FileNode Node, FilePlace? Place, PlaceRules Rules);

    // An entry on its way into a folder: where it goes, and what is there.
    private sealed record Arrival(FileNode Node, string[] Path, string To, DiskEntry? Existing, int Top, string Below);
}
