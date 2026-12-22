// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Dock;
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
        "Masked: <user N> a user's name, <id N> a number that can be an account's or a folder of userdata, <digits N> digits of an ssfn name, "
        + "<name N> a name that a person can have given, <hex N> a key or a hash, <redacted N> other personal data. Equal numbers stand for equal names in this text only.";

    private const string UsersFolder = "drive_c/users/";

    /// <summary>Writes the two lists of a session, or the one of them that there is.</summary>
    /// <param name="heading">The first lines, which must hold nothing personal.</param>
    /// <param name="during">The list from while the session ran, or null.</param>
    /// <param name="after">The list from after the cleanup, or null.</param>
    /// <param name="redactor">The redactor, with the values that only the app knows.</param>
    /// <returns>The text, with a line feed after each line.</returns>
    public static string OfSession(
        IReadOnlyList<string> heading, PrefixFileList? during, PrefixFileList? after, PersonalDataRedactor redactor)
    {
        ArgumentNullException.ThrowIfNull(heading);
        ArgumentNullException.ThrowIfNull(redactor);
        PrefixFileList[] lists = [.. new[] { during, after }.OfType<PrefixFileList>()];
        var mask = new PrefixNameMask(lists, redactor);
        List<string> lines = [.. heading];
        lines.Add("During the session: " + Describe(during));
        lines.Add("After the cleanup: " + Describe(after));
        AddNotes(lines, lists);
        AddTable(lines, entry => (CountOf(entry, during), CountOf(entry, after)), (during, after) switch
        {
            ({ Found: true }, { Found: true }) => DescribePair,
            (_, { Found: true }) => static (_, count) => count > 0 ? $"{count} after the cleanup. STILL THERE." : "0 after the cleanup.",
            _ => static (count, _) => $"{count} during the session.",
        });
        if (during is { Found: true } && after is { Found: true })
        {
            var before = during.Files.ToDictionary(file => file.Path, StringComparer.Ordinal);
            var later = after.Files.ToDictionary(file => file.Path, StringComparer.Ordinal);
            AddFiles(lines, "Only during the session", during.Files.Where(file => !later.ContainsKey(file.Path)), mask);
            AddFiles(lines, "Only after the cleanup", after.Files.Where(file => !before.ContainsKey(file.Path)), mask);
            AddRows(
                lines,
                "Changed in size or time",
                [.. during.Files
                    .Where(file => later.TryGetValue(file.Path, out var now) && now != file)
                    .Select(file => $"{Facts(file)} -> {Facts(later[file.Path])}  {mask.Mask(file)}{MarkOf(file)}")]);
        }

        if (during is { Found: true })
        {
            AddFiles(lines, "All during the session", during.Files, mask);
        }

        if (after is { Found: true })
        {
            AddFiles(lines, "All after the cleanup", after.Files, mask);
        }

        return Text(lines);
    }

    /// <summary>Writes one list that belongs to no session of this run of the app.</summary>
    /// <param name="heading">The first lines, which must hold nothing personal.</param>
    /// <param name="list">The list.</param>
    /// <param name="redactor">The redactor, with the values that only the app knows.</param>
    /// <returns>The text, with a line feed after each line.</returns>
    public static string OfOne(IReadOnlyList<string> heading, PrefixFileList list, PersonalDataRedactor redactor)
    {
        ArgumentNullException.ThrowIfNull(heading);
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(redactor);
        List<string> lines = [.. heading];
        lines.Add("The list: " + Describe(list));
        AddNotes(lines, [list]);
        AddTable(
            lines,
            entry => (CountOf(entry, list), 0),
            static (count, _) => count > 0 ? $"{count} found. STILL THERE, if no session runs." : "0 found.");
        if (list.Found)
        {
            AddFiles(lines, "All files", list.Files, new PrefixNameMask([list], redactor));
        }

        return Text(lines);
    }

    // The entry of the table that names a path, or null. Names match without regard to case, as in the
    // cleanup.
    internal static ValveCacheEntry? LoginStateOf(string path)
    {
        var slash = path.LastIndexOf('/');
        var folder = path[..(slash + 1)];
        var name = path[(slash + 1)..];
        return ValveCacheTable.Entries.FirstOrDefault(entry => entry.NameMatches(name) && FolderMatches(entry, folder));
    }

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

    private static string DescribePair(int during, int after) => string.Create(
        CultureInfo.InvariantCulture,
        $"{during} during the session, {after} after the cleanup. {(after > 0 ? "STILL THERE." : during > 0 ? "Gone, as it must be." : "Not seen.")}");

    private static string Describe(PrefixFileList? list) => list switch
    {
        null => "no list.",
        { Found: false } => $"looked at {Time(list.TakenAt)}, and there was no prefix.",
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

        if (lists.Any(list => !list.IsWhole))
        {
            lines.Add("A list is not whole, so a file that it does not name can still have been there.");
        }

        lines.Add(MaskingNote);
    }

    private static void AddTable(
        List<string> lines, Func<ValveCacheEntry, (int First, int Second)> count, Func<int, int, string> describe)
    {
        lines.Add(string.Empty);
        lines.Add("Login state (dock-host.md section 1.2), which must be gone after the cleanup:");
        foreach (var entry in ValveCacheTable.Entries)
        {
            var (first, second) = count(entry);
            lines.Add($"- {PlaceOf(entry)}: {describe(first, second)}");
        }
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

    private static string MarkOf(PrefixFile file) => LoginStateOf(file.Path) is null
        ? string.Empty
        : file.IsLink
            ? "  [a name of the login state, but a link, which the cleanup leaves alone]"
            : "  [login state: must be gone after the cleanup]";

    private static string Facts(PrefixFile file) => string.Create(
        CultureInfo.InvariantCulture, $"{Time(file.LastWrite)}  {(file.IsLink ? "link" : $"{file.Size} B")}");

    private static string Time(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string Text(List<string> lines) => string.Join('\n', lines) + "\n";
}
