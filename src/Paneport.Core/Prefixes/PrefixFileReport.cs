// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Dock;
using Paneport.Core.Security;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;

namespace Paneport.Core.Prefixes;

/// <summary>
/// Writes the lists of a prefix's files as text for the evidence record, by place and name only and with
/// every name masked (<c>docs/design/dock-host.md</c> section 1.8): what the table of Valve's cached login
/// state expects, then what differs between the two lists of a session, then the lists.
/// </summary>
public static class PrefixFileReport
{
    /// <summary>The line that says how the names are masked.</summary>
    public const string MaskingNote =
        "Masked: <user N> a user's or the Steam account's name, <id N> a number that can be an account's or a folder of userdata, <digits N> digits of an ssfn name, "
        + "<name N> a name that a person can have given, <key N> a key, a hash or a token, <redacted N> other personal data. Equal numbers stand for equal names in this text only.";

    /// <summary>The first line of a text.</summary>
    public const string ReadFirst = "Read this before you send it.";

    /// <summary>The line that says what the mask cannot know.</summary>
    public const string MaskingLimits =
        "The mask knows the names of the prefix's users, this device's names and the saved account's name, and nothing else of you. "
        + "It cannot know a nickname, a friend's name, a name in another spelling or language, or a word that you typed as a file's or a folder's name outside a user's folder. "
        + "A masked name among names that are known can be guessed. The times say when the prefix was used.";

    private const string UsersFolder = "drive_c/users/";

    /// <summary>Writes the two lists of a session, or the one of them that there is.</summary>
    /// <param name="heading">The first lines, which must hold nothing personal.</param>
    /// <param name="during">The list from while the session ran, or null.</param>
    /// <param name="after">
    /// The list from after the session, or null. Whether a cleanup ran before it is for the heading to say.
    /// </param>
    /// <param name="redactor">The redactor, with the values that only the app knows.</param>
    /// <param name="known">The names that only the app knows. None of them gets into the text.</param>
    /// <returns>The text, with a line feed after each line.</returns>
    public static string OfSession(
        IReadOnlyList<string> heading,
        PrefixFileList? during,
        PrefixFileList? after,
        PersonalDataRedactor redactor,
        PrefixKnownNames known)
    {
        ArgumentNullException.ThrowIfNull(heading);
        ArgumentNullException.ThrowIfNull(redactor);
        ArgumentNullException.ThrowIfNull(known);
        PrefixFileList[] lists = [.. new[] { during, after }.OfType<PrefixFileList>()];
        var mask = new PrefixNameMask(lists, redactor, known);
        List<string> lines = [ReadFirst, MaskingLimits, AccountNote(known.Account), .. heading];
        lines.Add("During the session: " + Describe(during));
        lines.Add("After the session: " + Describe(after));
        AddNotes(lines, lists);
        AddTable(lines, entry => VerdictOf(entry, during, after), string.Join(", ", new[]
        {
            during is null ? null : Counted($"{CountElsewhere(during)} in the list during the session"),
            after is null ? null : Counted($"{CountElsewhere(after)} in the list after it"),
        }.OfType<string>()));
        if (during is { State: PrefixFolderState.Listed } && after is { State: PrefixFolderState.Listed })
        {
            var before = during.Files.ToDictionary(file => file.Path, StringComparer.Ordinal);
            var later = after.Files.ToDictionary(file => file.Path, StringComparer.Ordinal);
            AddFiles(lines, "Only during the session", during.Files.Where(file => !later.ContainsKey(file.Path)), mask);
            AddFiles(lines, "Only after the session", after.Files.Where(file => !before.ContainsKey(file.Path)), mask);
            AddRows(
                lines,
                "Changed in size or time",
                [.. during.Files
                    .Where(file => later.TryGetValue(file.Path, out var now) && now != file)
                    .Select(file => $"{Facts(file)} -> {Facts(later[file.Path])}  {mask.Mask(file)}{MarkOf(file)}")]);
        }

        if (during is { State: PrefixFolderState.Listed })
        {
            AddFiles(lines, "All during the session", during.Files, mask);
        }

        if (after is { State: PrefixFolderState.Listed })
        {
            AddFiles(lines, "All after the session", after.Files, mask);
        }

        return Text(lines);
    }

    /// <summary>Writes one list that belongs to no session of this run of the app.</summary>
    /// <param name="heading">The first lines, which must hold nothing personal.</param>
    /// <param name="list">The list.</param>
    /// <param name="redactor">The redactor, with the values that only the app knows.</param>
    /// <param name="known">The names that only the app knows. None of them gets into the text.</param>
    /// <returns>The text, with a line feed after each line.</returns>
    public static string OfOne(
        IReadOnlyList<string> heading, PrefixFileList list, PersonalDataRedactor redactor, PrefixKnownNames known)
    {
        ArgumentNullException.ThrowIfNull(known);
        ArgumentNullException.ThrowIfNull(heading);
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(redactor);
        List<string> lines = [ReadFirst, MaskingLimits, AccountNote(known.Account), .. heading];
        lines.Add("The list: " + Describe(list));
        AddNotes(lines, [list]);
        AddTable(
            lines,
            entry => CountOf(entry, list) is var count and > 0
                ? Counted($"{count} found. STILL THERE, if no session runs.")
                : DoubtAbout(entry, list) ?? "Not there.",
            Counted($"{CountElsewhere(list)} in the list"));
        if (list.State == PrefixFolderState.Listed)
        {
            AddFiles(lines, "All files", list.Files, new PrefixNameMask([list], redactor, known));
        }

        return Text(lines);
    }

    private static string AccountNote(SavedAccountName account) => account.State switch
    {
        SavedAccountNameState.Known => "The name of the saved Steam account is masked.",
        SavedAccountNameState.NothingSaved => "No Steam sign-in is saved, so the name of a Steam account is not known here and is NOT masked.",
        _ => "A Steam sign-in may be saved, but its account name could not be read. It is NOT masked.",
    };

    // The entry of the table that names a path, or null. Names match without regard to case, as in the
    // cleanup.
    internal static ValveCacheEntry? LoginStateOf(string path) => ValveCacheTable.Entries.FirstOrDefault(entry => IsPlace(entry, path));

    private static bool FolderMatches(ValveCacheEntry entry, string folder)
    {
        var below = entry.Folder.Length == 0 ? "/" : $"/{entry.Folder}/";
        if (entry.Root == ValveCacheRoot.ClientFolder)
        {
            return string.Equals(folder, ClientInstaller.DefaultClientFolder + below, StringComparison.OrdinalIgnoreCase);
        }

        if (!folder.StartsWith(UsersFolder, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var end = folder.IndexOf('/', UsersFolder.Length);
        return end > UsersFolder.Length && string.Equals(folder[end..], below, StringComparison.OrdinalIgnoreCase);
    }

    private static int CountOf(ValveCacheEntry entry, PrefixFileList? list) =>
        list?.Files.Count(file => !file.IsLink && ReferenceEquals(LoginStateOf(file.Path), entry)) ?? 0;

    private static bool IsElsewhere(PrefixFile file)
    {
        var path = PrefixNameMask.WithoutLinkSuffix(file.Path);
        return LoginStateOf(path) is null && PrefixNameMask.LoginNameOf(path[(path.LastIndexOf('/') + 1)..]) is not null;
    }

    private static int CountElsewhere(PrefixFileList list) => list.Files.Count(IsElsewhere);

    // What the two lists say of an entry of the table. A file that a list does not name is gone only when
    // that list would have named it.
    private static string VerdictOf(ValveCacheEntry entry, PrefixFileList? during, PrefixFileList? after)
    {
        var first = CountOf(entry, during);
        var second = CountOf(entry, after);
        var seen = during is null ? string.Empty : Counted($"During the session: {first}. ");
        if (after is null)
        {
            return seen + "No list after it: no verdict.";
        }

        return seen + Counted($"After the session: {second}. ") + (
            second > 0 ? "STILL THERE."
            : DoubtAbout(entry, after) is { } doubt ? doubt
            : first > 0 ? "Gone, as it must be."
            : during is not null && DoubtAbout(entry, during) is null ? "Not seen."
            : "Not there. Whether it was there during the session is not known.");
    }

    // Why a list that does not name a file of an entry says nothing about it, or null when it does.
    private static string? DoubtAbout(ValveCacheEntry entry, PrefixFileList list) =>
        !list.IsWhole ? "Not in the list, which is not whole: no verdict."
        : IsBlocked(entry, list) ? "Not in the list, and a link or a folder stands at its place or above it: no verdict."
        : null;

    // Whether a link stands at the entry's place or on the way to it, or a folder at the place itself. The
    // cleanup and the walk enter no link, so the file could lie behind one.
    private static bool IsBlocked(ValveCacheEntry entry, PrefixFileList list) =>
        list.Files.Any(file => file.IsLink && LiesOnTheWay(entry, file.Path)) || list.Folders.Any(folder => IsPlace(entry, folder));

    private static bool LiesOnTheWay(ValveCacheEntry entry, string path)
    {
        var link = PrefixNameMask.WithoutLinkSuffix(path);
        if (IsPlace(entry, link))
        {
            return true;
        }

        var parts = link.Split('/');
        string[] place = entry.Root == ValveCacheRoot.ClientFolder
            ? [.. ClientInstaller.DefaultClientFolder.Split('/'), .. FoldersOf(entry)]
            : ["drive_c", "users", parts.Length > 2 ? parts[2] : string.Empty, .. FoldersOf(entry)];
        return parts.Length <= place.Length
            && parts.Zip(place).All(pair => string.Equals(pair.First, pair.Second, StringComparison.OrdinalIgnoreCase));
    }

    private static string[] FoldersOf(ValveCacheEntry entry) => entry.Folder.Length == 0 ? [] : entry.Folder.Split('/');

    private static bool IsPlace(ValveCacheEntry entry, string path)
    {
        var slash = path.LastIndexOf('/');
        return entry.NameMatches(path[(slash + 1)..]) && FolderMatches(entry, path[..(slash + 1)]);
    }

    private static string Counted(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private static string Describe(PrefixFileList? list) => list switch
    {
        null => "no list.",
        { State: PrefixFolderState.Missing } => $"looked at {Time(list.TakenAt)}, and there was no prefix.",
        { State: PrefixFolderState.NotAFolder } => $"looked at {Time(list.TakenAt)}, and a link or a file stood in the prefix's place. It was not followed.",
        { State: PrefixFolderState.Unreadable } => $"looked at {Time(list.TakenAt)}, and the prefix's folder could not be read. Nothing is known about its files.",
        _ => string.Create(
            CultureInfo.InvariantCulture,
            $"taken at {Time(list.TakenAt)}, {list.Files.Count(file => !file.IsLink)} files and {list.Files.Count(file => file.IsLink)} links."),
    };

    private static void AddNotes(List<string> lines, IReadOnlyList<PrefixFileList> lists)
    {
        foreach (var list in lists)
        {
            if (list.Unreadable > 0)
            {
                lines.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The list of {Time(list.TakenAt)} misses {list.Unreadable} entries that could not be read: locked, or gone during the walk."));
            }

            if (list.Limit is { } limit)
            {
                lines.Add(string.Create(
                    CultureInfo.InvariantCulture, $"The list of {Time(list.TakenAt)} stopped at the limit of {limit} entries. The prefix holds more."));
            }
        }

        if (lists.Any(list => list.State == PrefixFolderState.Listed && !list.IsWhole))
        {
            lines.Add("A list is not whole, so a file that it does not name can still have been there.");
        }

        if (lists.Any(list => list.State == PrefixFolderState.Listed && list.Template is null))
        {
            lines.Add("Paneport's list of the template's files is missing or damaged, so the names of system files can be masked too.");
        }

        lines.Add(MaskingNote);
    }

    private static void AddTable(List<string> lines, Func<ValveCacheEntry, string> describe, string elsewhere)
    {
        lines.Add(string.Empty);
        lines.Add("Login state (dock-host.md section 1.2), which must be gone after the cleanup:");
        foreach (var entry in ValveCacheTable.Entries)
        {
            lines.Add($"- {PlaceOf(entry)}: {describe(entry)}");
        }

        lines.Add($"The same names in another place, which the cleanup does not know: {(elsewhere.Length == 0 ? "no list" : elsewhere)}.");
    }

    private static string PlaceOf(ValveCacheEntry entry) =>
        (entry.Root == ValveCacheRoot.ClientFolder ? "client folder, " : "each user folder, ")
        + (entry.Folder.Length == 0 ? string.Empty : entry.Folder + "/") + entry.Name + (entry.NameIsPrefix ? "*" : string.Empty);

    private static void AddFiles(List<string> lines, string title, IEnumerable<PrefixFile> files, PrefixNameMask mask) =>
        AddRows(lines, title, [.. files.Select(file => $"{Facts(file)}  {mask.Mask(file)}{MarkOf(file)}")]);

    private static void AddRows(List<string> lines, string title, IReadOnlyList<string> rows)
    {
        lines.Add(string.Empty);
        lines.Add(string.Create(CultureInfo.InvariantCulture, $"{title} ({rows.Count}):"));
        lines.AddRange(rows);
    }

    private static string MarkOf(PrefixFile file) =>
        IsElsewhere(file) ? $"  [a name of the login state in another place{(file.IsLink ? ", a link" : string.Empty)}]"
        : LoginStateOf(PrefixNameMask.WithoutLinkSuffix(file.Path)) is null ? string.Empty
        : file.IsLink ? "  [a name of the login state, but a link, which the cleanup leaves alone]"
        : "  [login state: must be gone after the cleanup]";

    private static string Facts(PrefixFile file) => string.Create(
        CultureInfo.InvariantCulture, $"{Time(file.LastWrite)}  {(file.IsLink ? "link" : $"{file.Size} B")}");

    private static string Time(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string Text(List<string> lines) => string.Join('\n', lines) + "\n";
}
