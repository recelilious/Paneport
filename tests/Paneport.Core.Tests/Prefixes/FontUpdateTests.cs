// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Prefixes;
using Xunit;

namespace Paneport.Core.Tests.Prefixes;

// S8.4.8: an installed prefix from a template without the font for Chinese, Japanese and Korean
// letters gets it from the next one, with its value in the list of fonts and the names of Windows
// fonts that stand for it, by the update of S7.3.6.
public sealed class FontUpdateTests
{
    private const string Tahoma = "drive_c/windows/Fonts/tahoma.ttf";

    private const string Font = "drive_c/windows/Fonts/NotoSansCJK-Regular.ttc";

    // The two rules that eng/mac/make-template-prefix.sh puts into the marker for the font.
    private const string Rules =
        """
        { "file": "system.reg", "key": "Software\\Microsoft\\Windows NT\\CurrentVersion\\Fonts", "existing": "keep" },
        { "file": "user.reg", "key": "Software\\Wine\\Fonts\\Replacements", "existing": "keep" }
        """;

    private const string OldSystem =
        """
        WINE REGISTRY Version 2
        ;; All keys relative to REGISTRY\\Machine

        [Software\\Microsoft\\Windows NT\\CurrentVersion\\Fonts] 1700000000
        #time=1d9
        "Tahoma (TrueType)"="tahoma.ttf"

        """;

    private const string NewSystem =
        """
        WINE REGISTRY Version 2
        ;; All keys relative to REGISTRY\\Machine

        [Software\\Microsoft\\Windows NT\\CurrentVersion\\Fonts] 1800000000
        #time=1dd
        "Noto Sans CJK (TrueType)"="NotoSansCJK-Regular.ttc"
        "Tahoma (TrueType)"="tahoma.ttf"

        """;

    private const string OldUser =
        """
        WINE REGISTRY Version 2
        ;; All keys relative to REGISTRY\\User\\S-1-5-21-0-0-0-1000

        [Software\\Wine\\Drivers] 1700000000
        #time=1d9
        "Graphics"="null"

        """;

    // The server writes a native name with the code of each of its characters.
    private const string NewUser =
        """
        WINE REGISTRY Version 2
        ;; All keys relative to REGISTRY\\User\\S-1-5-21-0-0-0-1000

        [Software\\Wine\\Drivers] 1800000000
        #time=1dd
        "Graphics"="null"

        [Software\\Wine\\Fonts\\Replacements] 1800000000
        #time=1dd
        "MS Gothic"="Noto Sans Mono CJK JP"
        "SimSun"="Noto Sans Mono CJK SC"
        "\x5b8b\x4f53"="Noto Sans Mono CJK SC"

        """;

    // What a user of the old prefix set: another family for one of the names, and a value of the
    // list of fonts that names another file.
    private const string UsersNames =
        """

        [Software\\Wine\\Fonts\\Replacements] 1750000000
        #time=1db
        "SimSun"="A Font of the User's"

        """;

    private const string UsersFonts =
        """

        [Software\\Microsoft\\Windows NT\\CurrentVersion\\Fonts] 1750000000
        "Tahoma (TrueType)"="own-tahoma.ttf"

        """;

    private static readonly string s_addedSystem =
        """

        [Software\\Microsoft\\Windows NT\\CurrentVersion\\Fonts] 1800000000
        "Noto Sans CJK (TrueType)"="NotoSansCJK-Regular.ttc"

        """;

    private static readonly string s_addedUser =
        """

        [Software\\Wine\\Fonts\\Replacements] 1800000000
        "MS Gothic"="Noto Sans Mono CJK JP"
        "\x5b8b\x4f53"="Noto Sans Mono CJK SC"

        """;

    [Fact]
    public async Task AnUpdateFromATemplateWithoutTheFontAddsItItsValueAndTheNames()
    {
        using var workspace = await InstalledWithoutTheFont();
        Change(workspace, "system.reg", UsersFonts);
        Change(workspace, "user.reg", UsersNames);
        Assert.DoesNotContain(PrefixWorkspace.Tree(workspace.Prefix), entry => entry.StartsWith(Font, StringComparison.Ordinal));

        MakeTemplateWithTheFont(workspace, 15);
        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Updated, result.Outcome);
        Assert.Contains($"{Font}=the font", PrefixWorkspace.Tree(workspace.Prefix));
        // Only what the prefix lacks comes at the end, and what its user set stays as it is.
        Assert.Equal(Unix(OldSystem) + Unix(UsersFonts) + Unix(s_addedSystem), Read(workspace, "system.reg"));
        Assert.Equal(Unix(OldUser) + Unix(UsersNames) + Unix(s_addedUser), Read(workspace, "user.reg"));
    }

    [Fact]
    public async Task ASecondRunAddsNothingAndKeepsAChangedName()
    {
        using var workspace = await InstalledWithoutTheFont();
        var oldMarker = File.ReadAllBytes(Path.Combine(workspace.Prefix, TemplateMarker.FileName));
        MakeTemplateWithTheFont(workspace, 15);
        await workspace.Install();

        // The user gives a name that the update added another family, as the server then writes it.
        var changed = Read(workspace, "user.reg").Replace(
            "\"MS Gothic\"=\"Noto Sans Mono CJK JP\"", "\"MS Gothic\"=\"A Font of the User's\"", StringComparison.Ordinal);
        Assert.Contains("A Font of the User's", changed, StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(workspace.Prefix, "user.reg"), changed, Encoding.Latin1);
        var system = Read(workspace, "system.reg");

        // The same update once more, as after one that stopped before it wrote the marker, and then
        // the update to a later template.
        File.WriteAllBytes(Path.Combine(workspace.Prefix, TemplateMarker.FileName), oldMarker);
        var again = await workspace.Install();
        MakeTemplateWithTheFont(workspace, 16);
        var later = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Updated, again.Outcome);
        Assert.Equal(PrefixInstallOutcome.Updated, later.Outcome);
        Assert.Equal(system, Read(workspace, "system.reg"));
        Assert.Equal(changed, Read(workspace, "user.reg"));
        Assert.Contains($"{Font}=the font", PrefixWorkspace.Tree(workspace.Prefix));
    }

    // A prefix that the installer made from a template before version 15.
    private static async Task<PrefixWorkspace> InstalledWithoutTheFont()
    {
        var workspace = new PrefixWorkspace();
        workspace.MakeMaterializedTemplate(
            14,
            new Dictionary<string, string> { ["system.reg"] = Unix(OldSystem), ["user.reg"] = Unix(OldUser) },
            new Dictionary<string, string> { [Tahoma] = "fonts/tahoma.ttf" },
            new Dictionary<string, string> { ["fonts/tahoma.ttf"] = "tahoma" },
            PrefixWorkspace.Windows);
        await workspace.Install();
        return workspace;
    }

    private static void MakeTemplateWithTheFont(PrefixWorkspace workspace, int version) =>
        workspace.MakeMaterializedRegistryTemplate(
            version,
            new Dictionary<string, string> { ["system.reg"] = Unix(NewSystem), ["user.reg"] = Unix(NewUser) },
            new Dictionary<string, string> { [Tahoma] = "fonts/tahoma.ttf", [Font] = "fonts/NotoSansCJK-Regular.ttc" },
            new Dictionary<string, string> { ["fonts/tahoma.ttf"] = "tahoma", ["fonts/NotoSansCJK-Regular.ttc"] = "the font" },
            Rules,
            PrefixWorkspace.Windows);

    private static void Change(PrefixWorkspace workspace, string file, string appended) =>
        File.AppendAllText(Path.Combine(workspace.Prefix, file), Unix(appended), Encoding.Latin1);

    private static string Read(PrefixWorkspace workspace, string file) =>
        File.ReadAllText(Path.Combine(workspace.Prefix, file), Encoding.Latin1);

    // A checkout may give this file, and so its raw strings, the line ends of Windows.
    private static string Unix(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
