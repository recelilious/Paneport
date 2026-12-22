// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Paneport.Core.Dock;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;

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
/// <c>userdata</c>. The app adds the saved Steam account's name and the device's names. All are masked
/// wherever else they stand. A mask is not safe for more than one thread at a time.
/// </para>
/// <para>
/// When the rules clash, the name of a file of Valve's cached login state wins, since finding such a file
/// in any place is what the lists are for; then a person's name is masked; then a name stays readable. A
/// name that the prefix template puts into its place is no person's there: masked, it would tell a user's
/// name by the known names beside it.
/// </para>
/// </remarks>
internal sealed partial class PrefixNameMask
{
    private const string UserData = "userdata";
    private const string Id = "id";
    private const string User = "user";
    private const string Name = "name";
    private const string Key = "key";
    private const string Redacted = "redacted";

    // A run of this many digits is masked whatever stands beside it. A shorter one is a year, a version or
    // most app IDs and stays, unless the lists hold it as an account number.
    private const int ShortestNumber = 6;

    // A shorter word in a script with spaces is looked for only as a whole word or a part that a capital
    // letter or a digit bounds, or it would mask half of all names.
    private const int ShortestInside = 3;

    // From this length a word of letters and digits is a token rather than a name.
    private const int ShortestToken = 16;

    // Windows cuts a computer's name here.
    private const int LongestComputerName = 15;

    private const int MostDecodings = 3;

    private static readonly string[] s_userParents = ["users", "home", "Documents and Settings"];

    // The users that name no one: those of Windows, and the fixed one of Paneport's sessions.
    private static readonly HashSet<string> s_nobody =
        new(StringComparer.OrdinalIgnoreCase) { "Public", "paneport", "Default", "Default User", "All Users" };

    // Words that every prefix is full of. A user of such a name is masked where the user's folder stands,
    // and not elsewhere, where the word tells nothing.
    private static readonly HashSet<string> s_everywhere = new(StringComparer.OrdinalIgnoreCase)
    {
        "all", "app", "appdata", "application", "c", "config", "data", "default", "desktop", "documents", "drive", "file", "files",
        "local", "program", "programs", "public", "settings", "steam", "system", "the", "user", "users", "windows", "wine",
    };

    // What stays readable below a user's folder: the names that Windows, Wine and Valve's client give.
    // Any other name there can be one that a person typed.
    private static readonly HashSet<string> s_profileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "3D Objects", "AppData", "Application Data", "Contacts", "Cookies", "Credentials", "Crypto", "Desktop", "desktop.ini",
        "Documents", "Downloads", "Favorites", "History", "INetCache", "INetCookies", "Internet Explorer", "Links", "Local",
        "Local Settings", "LocalLow", "Microsoft", "Music", "My Documents", "My Games", "My Music", "My Pictures", "My Videos",
        "NetHood", "NTUSER.DAT", "Pictures", "PrintHood", "Programs", "Protect", "Recent", "Roaming", "Saved Games", "Searches",
        "SendTo", "Start Menu", "StartUp", "Steam", "SystemCertificates", "Temp", "Templates", "Temporary Internet Files",
        "Themes", "Valve", "Videos", "Windows",
    };

    // Below AppData/<one of these>/Steam the client names the files, not the person.
    private static readonly string[] s_appDataFolders = ["Local", "LocalLow", "Roaming"];
    private const string ClientData = "Steam";

    // What stays readable in an account's folder below userdata. Any other name there can be a game's save.
    private const string AccountSettings = "localconfig.vdf";

    // What every device of a kind is called, and the fixed computer name of Paneport's sessions.
    private static readonly HashSet<string> s_genericDevices =
        new(StringComparer.OrdinalIgnoreCase) { "iPhone", "iPad", "iPod", "iPodtouch", "localhost", "paneport" };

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

    // Names without their signs and spaces, to find them however a program joined their words.
    private readonly HashSet<string> _joinedNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _joinedDevices = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _template = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, int>> _numbers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _masked = new(StringComparer.Ordinal);

    // While a name is only tried, it uses up no number of the output.
    private bool _isTrying;

    public PrefixNameMask(IEnumerable<PrefixFileList> lists, PersonalDataRedactor redactor, PrefixKnownNames known)
    {
        _redactor = redactor;
        if (known.Account.Name is { } account)
        {
            LearnPerson(account);
        }

        foreach (var device in known.Devices.Select(Composed))
        {
            foreach (var joined in new[] { Joined(device), Joined(device.Length > LongestComputerName ? device[..LongestComputerName] : device) })
            {
                if (joined.Length >= ShortestInside && !s_genericDevices.Contains(joined) && !s_everywhere.Contains(joined))
                {
                    _joinedDevices.Add(joined);
                }
            }
        }

        foreach (var list in lists)
        {
            _template.UnionWith(list.Template ?? new HashSet<string>());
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
        var end = -1;
        for (var i = 0; i < parts.Length; i++)
        {
            var name = WithoutLinkSuffix(parts[i]);
            var isFolder = i < parts.Length - 1 || isLink;
            end += parts[i].Length + 1;
            var isAccounts = dataFrom >= 0 && i > dataFrom;
            var isWhole = isAccounts || (profileFrom >= 0 && i >= profileFrom && !IsProgramsOwn(parts, profileFrom, i));
            string? part;
            if (i == parts.Length - 1 && !(isFolder && IsUserFolder(parts, i)) && LoginNameOf(name) is { } login)
            {
                part = MaskLoginName(name, login, isWhole);
            }
            else if (dataFrom >= 0 && isFolder)
            {
                part = Numbered(Id, name);
            }
            else if (IsUserFolder(parts, i) && isFolder)
            {
                part = s_nobody.Contains(name) ? name : Numbered(User, name);
                profileFrom = profileFrom < 0 ? i + 1 : profileFrom;
            }
            else if (_template.Contains(i < parts.Length - 1 ? path[..(end + 1)] : path))
            {
                part = name;
            }
            else if (isWhole)
            {
                var isKnown = isAccounts
                    ? string.Equals(name, AccountSettings, StringComparison.OrdinalIgnoreCase)
                    : s_profileNames.Contains(name);
                part = isKnown ? name : MaskWhole(name);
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

    // The entry of the table that has a name, in whatever place, or null.
    internal static ValveCacheEntry? LoginNameOf(string name) => ValveCacheTable.Entries.FirstOrDefault(entry => entry.NameMatches(name));

    internal static string WithoutLinkSuffix(string name) =>
        name.EndsWith(ClientFolderEntry.WineLinkSuffix) ? name[..^1] : name;

    private static bool IsUserFolder(string[] parts, int index) =>
        index > 0 && s_userParents.Contains(parts[index - 1], StringComparer.OrdinalIgnoreCase);

    // Whether a part lies below AppData/Local/Steam and the like.
    private static bool IsProgramsOwn(string[] parts, int profile, int index) =>
        index >= profile + 3
        && string.Equals(parts[profile], "AppData", StringComparison.OrdinalIgnoreCase)
        && s_appDataFolders.Contains(parts[profile + 1], StringComparer.OrdinalIgnoreCase)
        && string.Equals(parts[profile + 2], ClientData, StringComparison.OrdinalIgnoreCase);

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

    private static string Joined(string text) => string.Concat(WordsOf(text));

    // Whether a script writes without spaces between words, or without capital letters, so that nothing
    // shows where a name begins inside a longer word.
    private static bool HasNoWordBounds(string word) =>
        word.EnumerateRunes().Any(rune => Rune.GetUnicodeCategory(rune) == UnicodeCategory.OtherLetter);

    // The parts of a word that a capital letter or a change between letters and digits bounds.
    private static List<string> PiecesOf(string word)
    {
        List<string> pieces = [];
        var start = 0;
        for (var i = 1; i <= word.Length; i++)
        {
            if (i == word.Length || char.IsDigit(word[i]) != char.IsDigit(word[i - 1])
                || (char.IsUpper(word[i]) && !char.IsUpper(word[i - 1])))
            {
                pieces.Add(word[start..i]);
                start = i;
            }
        }

        return pieces;
    }

    // Whether a word is a token rather than a name: long, and of letters and digits. The size of a
    // processor's words at its end, as in a library's name, does not count.
    private static bool IsToken(string word)
    {
        if (word.Length < ShortestToken || !word.Any(char.IsLetter))
        {
            return false;
        }

        var end = word.EndsWith("32", StringComparison.Ordinal) || word.EndsWith("64", StringComparison.Ordinal) ? 2 : 0;
        return word[..^end].Any(char.IsDigit);
    }

    // A name whose characters are written as %XX, in its plain form.
    private static string Decoded(string name)
    {
        for (var round = 0; round < MostDecodings && name.Contains('%', StringComparison.Ordinal); round++)
        {
            var decoded = Uri.UnescapeDataString(name);
            if (decoded == name)
            {
                break;
            }

            name = decoded;
        }

        return name;
    }

    private void LearnPerson(string raw)
    {
        foreach (var name in new[] { raw, Decoded(raw) }.Select(Composed).Distinct(StringComparer.Ordinal))
        {
            _userNames.Add(name);
            var words = WordsOf(name);
            foreach (var word in words.Where(word =>
                (word.Length > 1 || words.Count == 1 || HasNoWordBounds(word)) && !s_everywhere.Contains(word)))
            {
                _userWords.Add(word);
            }

            var joined = Joined(name);
            if (words.Count > 1 && joined.Length >= ShortestInside && !words.All(s_everywhere.Contains))
            {
                _joinedNames.Add(joined);
            }
        }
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
            LearnPerson(name);
        }
    }

    private string Numbered(string kind, string original)
    {
        if (_isTrying)
        {
            return $"<{kind}>";
        }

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

    // The table's own name stays, whoever is called like it. What follows the start of a name is masked as
    // elsewhere, and whole where a person can have typed it.
    private string MaskLoginName(string name, ValveCacheEntry login, bool isWhole)
    {
        var rest = login.NameIsPrefix ? name[login.Name.Length..] : string.Empty;
        return rest.Length == 0
            ? name
            : name[..login.Name.Length] + (
                rest.All(char.IsAsciiDigit) ? Numbered("digits", rest)
                : isWhole ? MaskWhole(rest)
                : MaskEncoded(Composed(rest), true));
    }

    private string MaskInside(string name)
    {
        if (!_masked.TryGetValue(name, out var masked))
        {
            _masked[name] = masked = MaskEncoded(Composed(name), name.Contains("ssfn", StringComparison.OrdinalIgnoreCase));
        }

        return masked;
    }

    // A name in which characters are written as %XX is read in its plain form, and shown in its own form
    // only when the plain one holds nothing to mask.
    private string MaskEncoded(string name, bool isGuardFile)
    {
        var plain = Composed(Decoded(name));
        if (plain == name)
        {
            return MaskPlain(name, isGuardFile);
        }

        _isTrying = true;
        var holdsSomething = MaskPlain(plain, isGuardFile) != plain;
        _isTrying = false;
        return holdsSomething ? Numbered(Redacted, name) : MaskPlain(name, isGuardFile);
    }

    private string MaskPlain(string name, bool isGuardFile)
    {
        var joined = Joined(name);
        if (HoldsPersonalData(name) || _joinedDevices.Any(device => joined.Contains(device, StringComparison.OrdinalIgnoreCase)))
        {
            return Numbered(Redacted, name);
        }

        // A user's name without a letter or a digit has no words to look for, and one of several words can
        // stand here with other signs between them.
        if (_userNames.Any(user => WordsOf(user).Count == 0 && name.Contains(user, StringComparison.OrdinalIgnoreCase))
            || _joinedNames.Any(user => joined.Contains(user, StringComparison.OrdinalIgnoreCase)))
        {
            return Numbered(Name, name);
        }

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
        if (_userWords.Any(user => user.Length >= ShortestInside || HasNoWordBounds(user)
            ? word.Contains(user, StringComparison.OrdinalIgnoreCase)
            : PiecesOf(word).Contains(user, StringComparer.OrdinalIgnoreCase)))
        {
            return Numbered(Name, word);
        }

        if (isGuardFile)
        {
            return Digits().Replace(word, match => Numbered("digits", match.Value));
        }

        // Keys and hashes, any of which can name a machine or an account.
        return IsToken(word) ? Numbered(Key, word) : HexadecimalOrDigits().Replace(word, MaskNumber);
    }

    private string MaskNumber(Match match) =>
        match.Value.All(char.IsDigit)
            ? match.Length >= ShortestNumber || _accounts.Contains(match.Value) ? Numbered(Id, match.Value) : match.Value
            : match.Value.Any(char.IsDigit) ? Numbered(Key, match.Value) : match.Value;

    // Whether a name holds more personal data than the numbers, which are masked one by one so that the
    // rest of the name stays readable. The redactor of C-0012 section 4 is made for lines of text, where a
    // space or a sign stands beside a value, so it also sees the name without its ending and without its
    // underscores.
    private bool HoldsPersonalData(string name)
    {
        // A date with a time has the form of an IP address. One that a further number follows can hold an
        // address, and is left as it is.
        name = DateAndTime().Replace(name, "date");
        var stem = Path.GetFileNameWithoutExtension(name);
        return OtherPersonalForm().IsMatch(name)
            || Redacts(name) || Redacts(stem) || Redacts(name.Replace('_', ' ')) || Redacts(stem.Replace('_', ' '));
    }

    private bool Redacts(string text)
    {
        var redacted = _redactor.Redact(text);
        return redacted != text && (!redacted.Contains('<', StringComparison.Ordinal) || OtherPlaceholder().IsMatch(redacted));
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    [GeneratedRegex(@"[0-9A-Fa-f]{8,}|\d+")]
    private static partial Regex HexadecimalOrDigits();

    // A year of four digits, month and day, with a time of day or without one.
    [GeneratedRegex(
        @"(?<!\d)(?:19|20)\d{2}[._-](?:0[1-9]|1[0-2])[._-](?:0[1-9]|[12]\d|3[01])"
        + @"(?:[T ._-]{1,3}(?:[01]\d|2[0-3])[._-][0-5]\d(?:[._-][0-5]\d)?(?![._-]?\d))?(?!\d)")]
    private static partial Regex DateAndTime();

    // With the signs that a file's name can have between their parts: an IP address, the two forms of a
    // Steam ID that are no single number, a UUID whatever stands beside it, and an e-mail address in any
    // script.
    [GeneratedRegex(
        @"(?<!\d)\d{1,3}(?:[._-]\d{1,3}){3}(?!\d)"
        + @"|STEAM[^A-Z0-9]?\d[^A-Z0-9]\d[^A-Z0-9]\d|(?<![A-Z])U[^A-Z0-9]1[^A-Z0-9]\d"
        + @"|[0-9A-F]{8}[^A-Z0-9][0-9A-F]{4}[^A-Z0-9][0-9A-F]{4}[^A-Z0-9][0-9A-F]{4}[^A-Z0-9][0-9A-F]{12}"
        + @"|[\w.%+'-]@[\w-]+\.",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OtherPersonalForm();

    [GeneratedRegex("<(?!steamid>|number>)")]
    private static partial Regex OtherPlaceholder();
}
