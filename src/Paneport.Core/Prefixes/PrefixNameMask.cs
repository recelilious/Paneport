// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Paneport.Core.Dock;
using Paneport.Core.Sessions;

namespace Paneport.Core.Prefixes;

/// <summary>
/// Takes out of the paths of a prefix what could tell a person, an account or a machine
/// (<c>docs/design/dock-host.md</c> section 1.8). It is the one place that masks them, and when in doubt
/// it masks.
/// </summary>
/// <remarks>
/// <para>
/// A masked part becomes its kind and a number, such as <c>&lt;id 1&gt;</c>. One mask serves the lists
/// that are compared, and equal parts get equal numbers in it, so two files stay two files, and a file
/// has the same name in both lists. The numbers count in the order of the output and say nothing about
/// the original, which a hash would, because an account number is short enough to try them all.
/// </para>
/// <para>
/// The names of users and account numbers are read from the lists themselves: a folder below
/// <c>users</c>, <c>home</c> or <c>Documents and Settings</c>, and a number directly below
/// <c>userdata</c>. They are then masked wherever else they stand. A mask is not safe for more than one
/// thread at a time.
/// </para>
/// </remarks>
internal sealed partial class PrefixNameMask
{
    private const string UserData = "userdata";
    private const string Id = "id";
    private const string User = "user";
    private const string Name = "name";

    // A run of this many digits is masked whatever stands beside it. A shorter one is a year, a version or
    // most app IDs and stays, unless the lists hold it as an account number.
    private const int ShortestNumber = 6;

    // A shorter word is looked for only as a whole word, or it would mask half of all names.
    private const int ShortestInside = 3;

    private static readonly string[] s_userParents = ["users", "home", "Documents and Settings"];

    // The users that name no one: those of Windows, and the fixed one of Paneport's sessions.
    private static readonly HashSet<string> s_nobody =
        new(StringComparer.OrdinalIgnoreCase) { "Public", "paneport", "Default", "Default User", "All Users" };

    // Words that every prefix is full of. A user of such a name is masked where the user's folder stands,
    // and not elsewhere, where the word tells nothing.
    private static readonly HashSet<string> s_everywhere = new(StringComparer.OrdinalIgnoreCase)
    {
        "all", "app", "appdata", "application", "config", "data", "default", "desktop", "documents", "drive", "file", "files",
        "local", "program", "programs", "public", "settings", "steam", "system", "the", "user", "users", "windows", "wine",
    };

    // What stays readable below a user's folder: the names that Windows, Wine and Valve's client give.
    // Any other name there can be one that a person typed.
    private static readonly HashSet<string> s_profileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "3D Objects", "AppData", "Application Data", "Contacts", "Cookies", "Desktop", "desktop.ini", "Documents", "Downloads",
        "Favorites", "History", "INetCache", "INetCookies", "Links", "Local", "Local Settings", "LocalLow", "Microsoft", "Music",
        "My Documents", "My Games", "My Music", "My Pictures", "My Videos", "NetHood", "NTUSER.DAT", "Pictures", "PrintHood",
        "Programs", "Recent", "Roaming", "Saved Games", "Searches", "SendTo", "Start Menu", "StartUp", "Steam", "Temp",
        "Templates", "Temporary Internet Files", "Videos", "Windows",
    };

    // Below AppData/<one of these>/<one of those> the programs name the files, not the person.
    private static readonly string[] s_appDataFolders = ["Local", "LocalLow", "Roaming"];
    private static readonly string[] s_knownPrograms = ["Steam", "Microsoft"];

    // Endings that may stay behind a masked name. Any other one is masked with it.
    private static readonly HashSet<string> s_endings = new(StringComparer.OrdinalIgnoreCase)
    {
        ".bak", ".bin", ".cfg", ".dat", ".db", ".dll", ".dmp", ".exe", ".ini", ".jpg", ".json", ".lnk", ".log", ".png", ".reg",
        ".sav", ".tmp", ".txt", ".url", ".vdf", ".xml", ".zip",
    };

    private readonly PersonalDataRedactor _redactor;
    private readonly HashSet<string> _accounts = new(StringComparer.Ordinal);
    private readonly HashSet<string> _userNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _userWords = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, int>> _numbers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _masked = new(StringComparer.Ordinal);

    public PrefixNameMask(IEnumerable<PrefixFileList> lists, PersonalDataRedactor redactor)
    {
        _redactor = redactor;
        foreach (var list in lists)
        {
            foreach (var folder in list.Folders)
            {
                Learn(folder.Split('/'));
            }

            // A link can stand where a folder would.
            foreach (var file in list.Files.Where(file => file.IsLink))
            {
                Learn(file.Path.Split('/'));
            }
        }
    }

    public string Mask(PrefixFile file) => Mask(file.Path, file.IsLink);

    public string Mask(string path, bool isLink)
    {
        var parts = path.Split('/');
        var masked = new string[parts.Length];
        var dataFrom = -1;
        var profileFrom = -1;
        for (var i = 0; i < parts.Length; i++)
        {
            var name = WithoutLinkSuffix(parts[i]);
            var isFolder = i < parts.Length - 1 || isLink;
            string? part;
            if (dataFrom >= 0 && isFolder)
            {
                part = Numbered(Id, name);
            }
            else if (IsUserFolder(parts, i) && isFolder)
            {
                part = s_nobody.Contains(name) ? name : Numbered(User, name);
                profileFrom = profileFrom < 0 ? i + 1 : profileFrom;
            }
            else if (profileFrom >= 0 && i >= profileFrom && !IsProgramsOwn(parts, profileFrom, i))
            {
                part = s_profileNames.Contains(name) ? name : MaskWhole(name);
            }
            else if (dataFrom >= 0 && i - dataFrom >= 3)
            {
                // A game's own files for one account, below userdata/<account>/<app>/<folder>.
                part = MaskWhole(name);
            }
            else
            {
                part = MaskInside(name);
            }

            if (dataFrom < 0 && string.Equals(name, UserData, StringComparison.OrdinalIgnoreCase))
            {
                dataFrom = i + 1;
            }

            masked[i] = part + parts[i][name.Length..];
        }

        return string.Join('/', masked);
    }

    private static string WithoutLinkSuffix(string name) =>
        name.EndsWith(ClientFolderEntry.WineLinkSuffix) ? name[..^1] : name;

    private static bool IsUserFolder(string[] parts, int index) =>
        index > 0 && s_userParents.Contains(parts[index - 1], StringComparer.OrdinalIgnoreCase);

    // Whether a part lies below AppData/Local/Steam and the like.
    private static bool IsProgramsOwn(string[] parts, int profile, int index) =>
        index >= profile + 3
        && string.Equals(parts[profile], "AppData", StringComparison.OrdinalIgnoreCase)
        && s_appDataFolders.Contains(parts[profile + 1], StringComparer.OrdinalIgnoreCase)
        && s_knownPrograms.Contains(parts[profile + 2], StringComparer.OrdinalIgnoreCase);

    private static bool IsWordPart(char character) =>
        char.IsLetterOrDigit(character) || char.IsSurrogate(character)
        || char.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    // One form for a letter with its accent, which two programs can write in two ways.
    private static string Composed(string text)
    {
        try
        {
            return text.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            // Not valid Unicode; the name is taken as it is.
            return text;
        }
    }

    private static List<string> WordsOf(string text)
    {
        List<string> words = [];
        for (var start = 0; start < text.Length;)
        {
            var end = start;
            while (end < text.Length && IsWordPart(text[end]))
            {
                end++;
            }

            if (end > start)
            {
                words.Add(text[start..end]);
            }

            start = end + 1;
        }

        return words;
    }

    private void Learn(string[] parts)
    {
        var last = parts.Length - 1;
        if (last == 0)
        {
            return;
        }

        var name = Composed(WithoutLinkSuffix(parts[last]));
        if (string.Equals(parts[last - 1], UserData, StringComparison.OrdinalIgnoreCase))
        {
            if (name.Length > 1 && name.All(char.IsDigit))
            {
                _accounts.Add(name);
            }
        }
        else if (IsUserFolder(parts, last) && !s_nobody.Contains(name) && name.Length > 0)
        {
            _userNames.Add(name);
            foreach (var word in WordsOf(name).Where(word => word.Length > 1 && !s_everywhere.Contains(word)))
            {
                _userWords.Add(word);
            }
        }
    }

    private string Numbered(string kind, string original)
    {
        if (!_numbers.TryGetValue(kind, out var numbers))
        {
            _numbers[kind] = numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        }

        if (!numbers.TryGetValue(original, out var number))
        {
            numbers[original] = number = numbers.Count + 1;
        }

        return string.Create(CultureInfo.InvariantCulture, $"<{kind} {number}>");
    }

    // The whole name, with an ending that tells nothing.
    private string MaskWhole(string name)
    {
        var ending = Path.GetExtension(name);
        return ending.Length > 0 && ending.Length < name.Length && s_endings.Contains(ending)
            ? Numbered(Name, name[..^ending.Length]) + ending
            : Numbered(Name, name);
    }

    private string MaskInside(string name)
    {
        if (!_masked.TryGetValue(name, out var masked))
        {
            _masked[name] = masked = MaskInsideNew(Composed(name));
        }

        return masked;
    }

    private string MaskInsideNew(string name)
    {
        if (HoldsPersonalData(name))
        {
            return Numbered("redacted", name);
        }

        // A user's name without a letter or a digit has no words to look for.
        if (_userNames.Any(user => WordsOf(user).Count == 0 && name.Contains(user, StringComparison.OrdinalIgnoreCase)))
        {
            return Numbered(Name, name);
        }

        var isGuardFile = name.Contains("ssfn", StringComparison.OrdinalIgnoreCase);
        var text = new StringBuilder();
        for (var start = 0; start < name.Length;)
        {
            var end = start;
            while (end < name.Length && IsWordPart(name[end]))
            {
                end++;
            }

            if (end > start)
            {
                text.Append(MaskWord(name[start..end], isGuardFile));
                start = end;
            }
            else
            {
                // A line break in a name would make two lines of the output, and other control and format
                // characters could turn the order of what is read.
                var category = char.GetUnicodeCategory(name[start]);
                text.Append(category is UnicodeCategory.Control or UnicodeCategory.Format
                    or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                    ? '\uFFFD'
                    : name[start]);
                start++;
            }
        }

        return text.ToString();
    }

    private string MaskWord(string word, bool isGuardFile)
    {
        if (_userWords.Contains(word))
        {
            return Numbered(User, word);
        }

        // The whole word goes, since "cus<user 1>er" would tell the name.
        if (_userWords.Any(user => user.Length >= ShortestInside && word.Contains(user, StringComparison.OrdinalIgnoreCase)))
        {
            return Numbered(Name, word);
        }

        if (isGuardFile)
        {
            return Digits().Replace(word, match => Numbered("digits", match.Value));
        }

        // Keys, hashes and the parts of a UUID, any of which can name a machine or an account.
        if (Hexadecimal().IsMatch(word))
        {
            return Numbered("hex", word);
        }

        return Digits().Replace(
            word,
            match => match.Length >= ShortestNumber || _accounts.Contains(match.Value) ? Numbered(Id, match.Value) : match.Value);
    }

    // Whether a name holds more personal data than the numbers, which are masked one by one so that the
    // rest of the name stays readable. The redactor of C-0012 section 4 is made for lines of text, where a
    // space or a sign stands beside a value, so it also sees the name without its ending and without its
    // underscores.
    private bool HoldsPersonalData(string name)
    {
        var stem = Path.GetFileNameWithoutExtension(name);
        return AddressOrSteamId().IsMatch(name)
            || Redacts(name) || Redacts(stem) || Redacts(name.Replace('_', ' ')) || Redacts(stem.Replace('_', ' '));
    }

    private bool Redacts(string text)
    {
        var redacted = _redactor.Redact(text);
        return redacted != text && (!redacted.Contains('<', StringComparison.Ordinal) || OtherPlaceholder().IsMatch(redacted));
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    [GeneratedRegex(@"^(?=[^0-9]*[0-9])(?=[^A-Fa-f]*[A-Fa-f])[0-9A-Fa-f]{8,}\z")]
    private static partial Regex Hexadecimal();

    // An IP address, and the two forms of a Steam ID that are no single number, with the signs that a
    // file's name can have between their parts.
    [GeneratedRegex(@"(?<!\d)\d{1,3}(?:[._-]\d{1,3}){3}(?!\d)|STEAM[ _-]\d[:_-]\d[:_-]\d|(?<![A-Z])U[:_-]1[:_-]\d", RegexOptions.IgnoreCase)]
    private static partial Regex AddressOrSteamId();

    [GeneratedRegex("<(?!steamid>|number>)")]
    private static partial Regex OtherPlaceholder();
}
