// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.RegularExpressions;
using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.Prefixes;

// The text of the lists for the L8 evidence record (docs/design/dock-host.md section 1.8).
public sealed partial class PrefixFileReportTests
{
    private const string Client = "drive_c/Program Files (x86)/Steam";

    private static readonly PersonalDataRedactor s_redactor = new([]);

    [Fact]
    public void ASessionsTextSaysWhatTheTableExpectsAndWhatDiffers()
    {
        var during = new FakePrefixFolderReader()
            .File(Client + "/ssfn4711", 9).File(Client + "/Config/Config.VDF").File(Client + "/logs/a.txt", 5).File(Client + "/keeps")
            .File("drive_c/users/robin/AppData/Local/Steam/local.vdf").List();
        var after = new FakePrefixFolderReader()
            .File(Client + "/config/config.vdf").File(Client + "/logs/a.txt", 6).File(Client + "/keeps").File(Client + "/new").List();

        var text = PrefixFileReport.OfSession(["First line."], during, after, s_redactor, PrefixKnownNames.None);

        const string Time = "2026-12-23T08:00:00Z";
        const string Mark = "  [login state: must be gone after the cleanup]";
        Assert.Contains("\nFirst line.\nDuring the session: taken at ", text, StringComparison.Ordinal);
        Assert.Contains(", 5 files and 0 links.\nAfter the session: taken at ", text, StringComparison.Ordinal);
        Assert.Contains(
            """
            Login state (dock-host.md section 1.2), which must be gone after the cleanup:
            - client folder, ssfn*: During the session: 1. After the session: 0. Gone, as it must be.
            - client folder, config/config.vdf: During the session: 1. After the session: 1. STILL THERE.
            - client folder, config/loginusers.vdf: During the session: 0. After the session: 0. Not seen.
            - client folder, local.vdf: During the session: 0. After the session: 0. Not seen.
            - each user folder, AppData/Local/Steam/local.vdf: During the session: 1. After the session: 0. Gone, as it must be.
            The same names in another place, which the cleanup does not know: 0 in the list during the session, 0 in the list after it.

            """.ReplaceLineEndings("\n") + "\nOnly during the session (3):\n",
            text,
            StringComparison.Ordinal);
        Assert.Contains($"\n{Time}  9 B  {Client}/ssfn<digits 1>{Mark}\n", text, StringComparison.Ordinal);
        Assert.Contains($"\n{Time}  1 B  drive_c/users/<user 1>/AppData/Local/Steam/local.vdf{Mark}\n", text, StringComparison.Ordinal);
        Assert.Contains($"\nOnly after the session (2):\n{Time}  1 B  {Client}/config/config.vdf{Mark}\n{Time}  1 B  {Client}/new\n", text, StringComparison.Ordinal);
        Assert.Contains($"\nChanged in size or time (1):\n{Time}  5 B -> {Time}  6 B  {Client}/logs/a.txt\n", text, StringComparison.Ordinal);
        Assert.Contains("\nAll during the session (5):\n", text, StringComparison.Ordinal);
        Assert.Contains("\nAll after the session (4):\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("robin", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("4711", text, StringComparison.Ordinal);
        Assert.DoesNotContain("not whole", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ALoginFileInAnotherPlaceIsMarkedAndCounted()
    {
        const string Mark = "  [a name of the login state in another place";
        var list = new FakePrefixFolderReader()
            .File("drive_c/users/robin/Documents/config.vdf").File("drive_c/ssfn4711").Link("drive_c/loginusers.vdf").File(Client + "/ssfn1").List();

        var alone = PrefixFileReport.OfOne([], list, s_redactor, PrefixKnownNames.None);
        var pair = PrefixFileReport.OfSession([], list, new FakePrefixFolderReader().File("a").List(), s_redactor, PrefixKnownNames.None);

        Assert.Contains($"drive_c/users/<user 1>/Documents/config.vdf{Mark}]\n", alone, StringComparison.Ordinal);
        Assert.Contains($"drive_c/ssfn<digits 2>{Mark}]\n", alone, StringComparison.Ordinal);
        Assert.Contains($"drive_c/loginusers.vdf{Mark}, a link]\n", alone, StringComparison.Ordinal);
        Assert.Contains("The same names in another place, which the cleanup does not know: 3 in the list.\n", alone, StringComparison.Ordinal);
        Assert.Contains(": 3 in the list during the session, 0 in the list after it.\n", pair, StringComparison.Ordinal);
    }

    [Fact]
    public void ATextBeginsWithWhatItsReaderMustKnow()
    {
        var without = PrefixFileReport.OfOne(["Heading."], new FakePrefixFolderReader().List(), s_redactor, PrefixKnownNames.None);
        var with = PrefixFileReport.OfSession(["Heading."], new FakePrefixFolderReader().Template("a").List(), null, s_redactor, PrefixKnownNames.None);

        Assert.All([without, with], text => Assert.StartsWith(
            $"Read this before you send it.\n{PrefixFileReport.MaskingLimits}\nNo Steam sign-in is saved, ", text, StringComparison.Ordinal));
        Assert.Contains("list of the template's files is missing or damaged", without, StringComparison.Ordinal);
        Assert.DoesNotContain("list of the template's files is missing or damaged", with, StringComparison.Ordinal);
    }

    [Fact]
    public void AListThatIsNotWholeSaysHowManyEntriesItMissesAndWhereItStopped()
    {
        var reader = new FakePrefixFolderReader().File("a").Gone("b").File("c");

        var text = PrefixFileReport.OfOne([], reader.List(2), s_redactor, PrefixKnownNames.None);

        Assert.Contains("misses 1 entries that could not be read", text, StringComparison.Ordinal);
        Assert.Contains("stopped at the limit of 2 entries. The prefix holds more.", text, StringComparison.Ordinal);
        Assert.Contains("A list is not whole", text, StringComparison.Ordinal);
    }

    [Fact]
    public void OneListAloneNeverSaysThatAFileIsGone()
    {
        var list = new FakePrefixFolderReader().File(Client + "/ssfn1").List();

        var during = PrefixFileReport.OfSession([], list, null, s_redactor, PrefixKnownNames.None);
        var after = PrefixFileReport.OfSession([], null, list, s_redactor, PrefixKnownNames.None);
        var alone = PrefixFileReport.OfOne([], list, s_redactor, PrefixKnownNames.None);

        Assert.Contains("After the session: no list.", during, StringComparison.Ordinal);
        Assert.Contains("ssfn*: During the session: 1. No list after it: no verdict.\n", during, StringComparison.Ordinal);
        Assert.Contains("During the session: no list.", after, StringComparison.Ordinal);
        Assert.Contains("ssfn*: After the session: 1. STILL THERE.\n", after, StringComparison.Ordinal);
        Assert.Contains("ssfn*: 1 found. STILL THERE, if no session runs.\n", alone, StringComparison.Ordinal);
        Assert.All([during, after, alone], text => Assert.DoesNotContain("Gone, as it must be", text, StringComparison.Ordinal));
    }

    // Each way in which a file can be missing from a list without being gone.
    [Theory]
    [InlineData("locked folder", "Not in the list, which is not whole: no verdict.")]
    [InlineData("locked file", "Not in the list, which is not whole: no verdict.")]
    [InlineData("limit", "Not in the list, which is not whole: no verdict.")]
    [InlineData("no folder", "Not in the list, which is not whole: no verdict.")]
    [InlineData("unreadable prefix", "Not in the list, which is not whole: no verdict.")]
    [InlineData("link at the place", "Not in the list, and a link or a folder stands at its place or above it: no verdict.")]
    [InlineData("Wine's link above", "Not in the list, and a link or a folder stands at its place or above it: no verdict.")]
    [InlineData("link far above", "Not in the list, and a link or a folder stands at its place or above it: no verdict.")]
    [InlineData("folder at the place", "Not in the list, and a link or a folder stands at its place or above it: no verdict.")]
    public void AFileIsNotCalledGoneWhenTheListCouldNotHaveNamedIt(string way, string verdict)
    {
        const string File = Client + "/config/config.vdf";
        var whole = new FakePrefixFolderReader().File(File).List();
        var reader = new FakePrefixFolderReader().File("a").File("b/c");
        var limit = PrefixFileLister.MaxEntries;
        switch (way)
        {
            case "locked folder":
                reader.File(File).LockedFolders.Add(Client + "/config");
                break;
            case "locked file":
                reader.File(File).LockedEntries.Add(File);
                break;
            case "limit":
                limit = 2;
                break;
            case "no folder":
                reader = new FakePrefixFolderReader().Gone(string.Empty);
                break;
            case "unreadable prefix":
                reader.LockedFolders.Add(string.Empty);
                break;
            case "link at the place":
                reader.Link(File);
                break;
            case "Wine's link above":
                reader.File(Client + "/CONFIG?");
                break;
            case "link far above":
                reader.Link("drive_c");
                break;
            default:
                reader.Folder(File);
                break;
        }

        var list = reader.List(limit);
        var pair = PrefixFileReport.OfSession([], whole, list, s_redactor, PrefixKnownNames.None);
        var after = PrefixFileReport.OfSession([], null, list, s_redactor, PrefixKnownNames.None);
        var alone = PrefixFileReport.OfOne([], list, s_redactor, PrefixKnownNames.None);

        Assert.Contains("config/config.vdf: During the session: 1. After the session: 0. " + verdict + "\n", pair, StringComparison.Ordinal);
        Assert.Contains("config/config.vdf: After the session: 0. " + verdict + "\n", after, StringComparison.Ordinal);
        Assert.Contains("config/config.vdf: " + verdict + "\n", alone, StringComparison.Ordinal);

        // A first list with the same gap does not let the second say that nothing was seen.
        var unknown = PrefixFileReport.OfSession([], list, new FakePrefixFolderReader().File("a").List(), s_redactor, PrefixKnownNames.None);
        Assert.Contains(
            "config/config.vdf: During the session: 0. After the session: 0. Not there. Whether it was there during the session is not known.\n",
            unknown,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ALinkOfAUsersFolderHidesOnlyWhatLiesBelowUsers()
    {
        var text = PrefixFileReport.OfOne([], new FakePrefixFolderReader().Link("drive_c/users/robin").Link(Client + "/logs").List(), s_redactor, PrefixKnownNames.None);

        Assert.Contains("client folder, config/config.vdf: Not there.\n", text, StringComparison.Ordinal);
        Assert.Contains("each user folder, AppData/Local/Steam/local.vdf: Not in the list, and a link", text, StringComparison.Ordinal);
    }

    [Fact]
    public void APrefixThatCannotBeReadIsNotReportedAsMissing()
    {
        var reader = new FakePrefixFolderReader();
        reader.LockedEntries.Add(string.Empty);

        var text = PrefixFileReport.OfOne([], reader.List(), s_redactor, PrefixKnownNames.None);

        Assert.Contains("the prefix's folder could not be read. Nothing is known about its files.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("no prefix", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ALinkOfALoginStatesNameIsMarkedAsOneThatTheCleanupLeaves()
    {
        var text = PrefixFileReport.OfOne([], new FakePrefixFolderReader().Link(Client + "/local.vdf").List(), s_redactor, PrefixKnownNames.None);

        Assert.Contains("client folder, local.vdf: Not in the list, and a link or a folder stands at its place or above it: no verdict.", text, StringComparison.Ordinal);
        Assert.Contains("  link  " + Client + "/local.vdf  [a name of the login state, but a link, which the cleanup leaves alone]", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Client + "/ssfn1", true)]
    [InlineData("DRIVE_C/program files (X86)/steam/SSFN1", true)]
    [InlineData(Client + "/below/ssfn1", false)]
    [InlineData(Client + "/config/config.vdf", true)]
    [InlineData(Client + "/config.vdf", false)]
    [InlineData(Client + "/config/local.vdf", false)]
    [InlineData("drive_c/users/a/AppData/Local/Steam/local.vdf", true)]
    [InlineData("drive_c/users/a/b/AppData/Local/Steam/local.vdf", false)]
    [InlineData("drive_c/users/AppData/Local/Steam/local.vdf", false)]
    [InlineData("local.vdf", false)]
    public void TheTableNamesAFileInItsPlaceOnly(string path, bool named) =>
        Assert.Equal(named, PrefixFileReport.LoginStateOf(path) is not null);

    // The design's table and the code's say the same, row by row.
    [Fact]
    public void TheTableIsTheOneOfTheDesign()
    {
        var design = File.ReadAllText(CompatTestFiles.Repository("docs", "design", "dock-host.md")).ReplaceLineEndings("\n");
        var start = design.IndexOf("### 1.2 ", StringComparison.Ordinal);
        var section = design[start..design.IndexOf("### 1.3 ", StringComparison.Ordinal)];

        var rows = Row().Matches(section).Select(match => (match.Groups["root"].Value, match.Groups["file"].Value));

        Assert.Equal(
            ValveCacheTable.Entries.Select(entry => (
                entry.Root == ValveCacheRoot.ClientFolder ? "Client folder" : "Each Wine user folder",
                (entry.Folder.Length == 0 ? string.Empty : entry.Folder + "/") + entry.Name + (entry.NameIsPrefix ? "*" : string.Empty))),
            rows);
    }

    [GeneratedRegex(@"^\| `(?<file>[^`]+)`[^|]*\| (?<root>[^|]+) \|", RegexOptions.Multiline)]
    private static partial Regex Row();
}
