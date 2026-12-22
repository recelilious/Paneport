// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Xunit;

namespace Paneport.Core.Tests.Prefixes;

// S7.3.6: what an update adds to the registry of an installed prefix. The first template is one from
// before 32-bit programs, the second one names their emulator and brings the 32-bit half.
public sealed class RegistryUpdateTests
{
    private const string Rules =
        """
        { "file": "system.reg", "key": "Software\\Microsoft\\Wow64", "existing": "replace" },
        { "file": "system.reg", "key": "Software\\Wow6432Node", "existing": "keep" }
        """;

    private const string OldSystem =
        """
        WINE REGISTRY Version 2
        ;; All keys relative to REGISTRY\\Machine

        #arch=win64

        [Software\\Microsoft\\Wow64\\amd64] 1700000000
        #time=1d9
        @="libarm64ecfex.dll"

        [Software\\Microsoft\\Wow64\\x86] 1700000000
        #time=1d9
        @="xtajit.dll"

        [Software\\Title] 1700000001
        #time=1da
        "Data"=hex:01,02,03,\
          04,05
        "Name"="A \"quoted\" \\ name"

        """;

    private const string NewSystem =
        """
        WINE REGISTRY Version 2
        ;; All keys relative to REGISTRY\\Machine

        #arch=win64

        [Software\\Microsoft\\Wow64\\amd64] 1800000000
        #time=1dd
        @="libarm64ecfex.dll"

        [Software\\Microsoft\\Wow64\\x86] 1800000000
        #time=1dd
        @="libwow64fex.dll"

        [Software\\Microsoft\\Wow64Other] 1800000000
        #time=1dd
        "Unnamed"="by no rule"

        [Software\\Wow6432Node\\Classes] 1800000000
        #time=1dd
        #link
        "SymbolicLinkValue"=hex(6):5c,00,52,\
          00,65,00

        [Software\\Wow6432Node\\Microsoft\\DirectX] 1800000000
        #time=1dd
        "Installed"=dword:00000001
        "Version"="4.09.00.0904"

        """;

    private static readonly string s_added =
        """

        [Software\\Microsoft\\Wow64\\x86] 1800000000
        @="libwow64fex.dll"

        [Software\\Wow6432Node\\Classes] 1800000000
        #time=1dd
        #link
        "SymbolicLinkValue"=hex(6):5c,00,52,\
          00,65,00

        [Software\\Wow6432Node\\Microsoft\\DirectX] 1800000000
        #time=1dd
        "Installed"=dword:00000001
        "Version"="4.09.00.0904"

        """;

    [Fact]
    public async Task AnUpdateAddsTheNamedKeysAtTheEndAndRewritesNothing()
    {
        using var workspace = await Installed(OldSystem);
        workspace.MakeRegistryTemplate(3, Files(NewSystem), Rules, PrefixWorkspace.Windows);

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Updated, result.Outcome);
        Assert.Equal(Unix(OldSystem) + Unix(s_added), Read(workspace));
        Assert.Contains(workspace.Log.Lines, line => line.Message == "Added 2 keys and 4 values of the template to system.reg.");
        Assert.DoesNotContain(PrefixWorkspace.Tree(workspace.Prefix), entry => entry.Contains(".paneport-tmp", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnUpdateThatRunsAgainAddsNothingTwice()
    {
        using var workspace = await Installed(OldSystem);
        var oldMarker = File.ReadAllBytes(Path.Combine(workspace.Prefix, TemplateMarker.FileName));
        workspace.MakeRegistryTemplate(3, Files(NewSystem), Rules, PrefixWorkspace.Windows);
        await workspace.Install();
        var once = Read(workspace);

        // As after an update that stopped before it wrote the marker.
        File.WriteAllBytes(Path.Combine(workspace.Prefix, TemplateMarker.FileName), oldMarker);
        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Updated, result.Outcome);
        Assert.Equal(once, Read(workspace));
    }

    [Theory]
    [InlineData("system.reg", false)]
    [InlineData(TemplateMarker.FileName, true)]
    public async Task AnInterruptedUpdateLeavesAWholeRegistryAndTheNextOneFinishes(string interrupted, bool added)
    {
        using var workspace = await Installed(OldSystem);
        var oldMarker = File.ReadAllBytes(Path.Combine(workspace.Prefix, TemplateMarker.FileName));
        workspace.MakeRegistryTemplate(3, Files(NewSystem), Rules, PrefixWorkspace.Windows);
        var after = Unix(OldSystem) + Unix(s_added);

        var stopped = await workspace.Install(new FlakyPrefixFiles(failReplacing: interrupted));

        Assert.Equal(PrefixInstallOutcome.Failed, stopped.Outcome);
        Assert.Equal(added ? after : Unix(OldSystem), Read(workspace));
        Assert.Equal(oldMarker, File.ReadAllBytes(Path.Combine(workspace.Prefix, TemplateMarker.FileName)));

        var finished = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Updated, finished.Outcome);
        Assert.Equal(after, Read(workspace));
    }

    [Fact]
    public async Task NamesAreComparedAsTheServerReadsThem()
    {
        // The two files write the same names with other escapes, letter case and line ends.
        const string Title =
            """

            [Software\\Wow6432Node\\a \] b\xe9] 1750000000
              "q\"\xE9t"="its own"
            "\e"="its own"

            """;
        const string Wanted =
            """
            WINE REGISTRY Version 2

            [Software\\Wow6432Node\\A \x5d b\xc9] 1800000000
            "Q\x22\xc9T"="the template's"
            "\x1b"="the template's"
            "q"="new"

            """;
        var installed = OldSystem.ReplaceLineEndings("\r\n") + Title.ReplaceLineEndings("\r\n");
        using var workspace = await Installed(installed, asIs: true);
        workspace.MakeRegistryTemplate(
            3,
            Files(Wanted),
            """{ "file": "system.reg", "key": "Software\\Wow6432Node", "existing": "keep" }""",
            PrefixWorkspace.Windows);

        await workspace.Install();

        const string Added =
            """

            [Software\\Wow6432Node\\A \x5d b\xc9] 1800000000
            "q"="new"

            """;
        Assert.Equal(installed + Unix(Added), Read(workspace));
    }

    [Theory]
    [InlineData(@"Software\\Wow6432Node\\Clients")]
    [InlineData(@"Software\\Wow6432Node\\Clients\\Mail")]
    public async Task NothingIsAddedThroughALinkOfThePrefix(string link)
    {
        // The server would follow the link and change the key that it names, which no rule covers.
        var title =
            $"""

            [{link}] 1750000000
            #link
            "SymbolicLinkValue"=hex(6):5c,00

            """;
        const string Wanted =
            """
            WINE REGISTRY Version 2

            [Software\\Wow6432Node\\Clients\\Mail] 1800000000
            @="Native Mail Client"

            """;
        using var workspace = await Installed(OldSystem + title);
        workspace.MakeRegistryTemplate(
            3,
            Files(Wanted),
            """{ "file": "system.reg", "key": "Software\\Wow6432Node", "existing": "replace" }""",
            PrefixWorkspace.Windows);

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Updated, result.Outcome);
        Assert.Equal(Unix(OldSystem + title), Read(workspace));
    }

    [Fact]
    public async Task KeepLeavesWhatATitleWroteAndAddsWhatIsMissing()
    {
        // Another letter case names the same key and the same value.
        const string Title =
            """

            [Software\\WOW6432Node\\Microsoft\\DirectX] 1750000000
            #time=1db
            "version"="its own"

            [Software\\Wow6432Node\\Classes\\Of its own] 1750000000
            #time=1db

            """;
        using var workspace = await Installed(OldSystem + Title);
        workspace.MakeRegistryTemplate(3, Files(NewSystem), Rules, PrefixWorkspace.Windows);

        await workspace.Install();

        // The link stays away: the prefix has real keys below its name.
        const string Added =
            """

            [Software\\Microsoft\\Wow64\\x86] 1800000000
            @="libwow64fex.dll"

            [Software\\Wow6432Node\\Microsoft\\DirectX] 1800000000
            "Installed"=dword:00000001

            """;
        Assert.Equal(Unix(OldSystem) + Unix(Title) + Unix(Added), Read(workspace));
    }

    [Fact]
    public async Task TheLastOfTwoSectionsOfAKeyCounts()
    {
        const string Again =
            """

            [Software\\Microsoft\\Wow64\\x86] 1800000000
            @="libwow64fex.dll"

            """;
        using var workspace = await Installed(OldSystem + Again);
        workspace.MakeRegistryTemplate(
            3,
            Files(NewSystem),
            """{ "file": "system.reg", "key": "Software\\Microsoft\\Wow64", "existing": "replace" }""",
            PrefixWorkspace.Windows);

        await workspace.Install();

        Assert.Equal(Unix(OldSystem) + Unix(Again), Read(workspace));
    }

    [Fact]
    public async Task AFileWithoutItsLastLineFeedGetsOneBeforeTheAdditions()
    {
        using var workspace = await Installed(OldSystem.TrimEnd());
        workspace.MakeRegistryTemplate(3, Files(NewSystem), Rules, PrefixWorkspace.Windows);

        await workspace.Install();

        Assert.Equal(Unix(OldSystem.TrimEnd()) + "\n" + Unix(s_added), Read(workspace));
    }

    [Theory]
    [InlineData("REGEDIT4\n\n[Software]\n")]
    [InlineData("")]
    public async Task APrefixWhoseFileIsNoRegistryIsUpdatedWithAWarning(string content)
    {
        using var workspace = await Installed(content);
        workspace.MakeRegistryTemplate(3, Files(NewSystem), Rules, PrefixWorkspace.Windows);

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Updated, result.Outcome);
        Assert.Equal(content, Read(workspace));
        Assert.Contains(workspace.Log.Lines, line => line.Level == LogLevel.Warning && line.Message.Contains("system.reg", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ATemplateWithoutAKeyThatItsRulesNameChangesNothing()
    {
        using var workspace = await Installed(OldSystem);
        var before = PrefixWorkspace.Tree(workspace.Prefix);
        workspace.MakeRegistryTemplate(3, Files(OldSystem), Rules, PrefixWorkspace.Windows);

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Failed, result.Outcome);
        Assert.Equal(@"registry key missing in the template's system.reg: Software\Wow6432Node", result.FailureReason);
        Assert.Equal(before, PrefixWorkspace.Tree(workspace.Prefix));
    }

    private static Dictionary<string, string> Files(string system, bool asIs = false) => new()
    {
        ["drive_c/windows/win.ini"] = "ini",
        ["system.reg"] = asIs ? system : Unix(system),
    };

    private static async Task<PrefixWorkspace> Installed(string system, bool asIs = false)
    {
        var workspace = new PrefixWorkspace();
        workspace.MakeTemplate(2, Files(system, asIs), PrefixWorkspace.Windows);
        await workspace.Install();
        return workspace;
    }

    private static string Read(PrefixWorkspace workspace) =>
        File.ReadAllText(Path.Combine(workspace.Prefix, "system.reg"), Encoding.Latin1);

    // A checkout may give this file, and so its raw strings, the line ends of Windows.
    private static string Unix(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
