// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Steam;
using Xunit;

namespace Paneport.Core.Tests.Library;

// S7.1.2: each row of the depot table of the design's section 4, over synthetic apps.
public sealed class DepotChoiceTests
{
    private const uint AppId = 4_100_000_100;

    private static readonly Func<string, bool> s_plain = name => !name.Contains('/', StringComparison.Ordinal);

    [Fact]
    public void AnOwnedPublicWindowsDepotIsInstalled()
    {
        var result = Choose(Depot(1, size: 500));

        Assert.True(result.CanInstall);
        var chosen = Assert.Single(result.Depots);
        Assert.Equal(new Paneport.Core.Downloads.DepotVersion(AppId, AppId + 1, 1001), chosen.Version);
        Assert.Equal(500UL, chosen.Size);
        Assert.Equal(500UL, result.TotalSize);
        Assert.Equal("english", result.Language);
    }

    [Fact]
    public void ADepotWithoutAManifestIsLeftOut() =>
        AssertOnly([2], Depot(1, manifest: null), Depot(2));

    [Fact]
    public void ADepotOutsideTheAccountsPackagesIsLeftOut() =>
        AssertOnly([2], Depot(1, edit: d => d with { IsOwned = false }), Depot(2));

    [Fact]
    public void ADepotWithoutWindowsContentIsLeftOut() =>
        AssertOnly([2], Depot(1, edit: d => d with { IsWindows = false }), Depot(2));

    [Fact]
    public void ADepotOfADlcIsLeftOut() =>
        AssertOnly([2], Depot(1, edit: d => d with { DlcAppId = 4_100_000_900 }), Depot(2));

    [Fact]
    public void ALowViolenceDepotIsLeftOut() =>
        AssertOnly([2], Depot(1, edit: d => d with { IsLowViolence = true }), Depot(2));

    [Fact]
    public void ASharedInstallDepotIsLeftOut() =>
        AssertOnly([2], Depot(1, edit: d => d with { IsSharedInstall = true }), Depot(2));

    [Fact]
    public void ADepotTakenFromAnotherAppKeepsThatAppForItsKey()
    {
        var result = Choose(Depot(1, contentApp: 4_100_000_500));

        Assert.Equal(4_100_000_500u, Assert.Single(result.Depots).Version.AppId);
    }

    [Fact]
    public void A32BitDepotIsLeftOutWhenADepotFor64BitSystemsRemains() =>
        AssertOnly([1, 3], Depot(1, edit: d => d with { Architecture = 64 }), Depot(2, edit: d => d with { Architecture = 32 }), Depot(3));

    [Fact]
    public void A32BitDepotIsInstalledWhenNoDepotIsFor64BitSystems() =>
        AssertOnly([1, 2], Depot(1, edit: d => d with { Architecture = 32 }), Depot(2));

    [Fact]
    public void A64BitDepotThatIsLeftOutForAnotherReasonDoesNotKeepOutA32BitDepot() =>
        AssertOnly([2], Depot(1, edit: d => d with { Architecture = 64, IsLowViolence = true }), Depot(2, edit: d => d with { Architecture = 32 }));

    [Fact]
    public void ADepotOfAnUnknownWordSizeIsLeftOut() =>
        AssertOnly([2], Depot(1, edit: d => d with { Architecture = 16 }), Depot(2));

    [Fact]
    public void OnlyTheWantedLanguageIsInstalledAlongWithDepotsWithoutOne()
    {
        var result = Choose(
            "schinese",
            Depot(1),
            Depot(2, edit: d => d with { Language = "english" }),
            Depot(3, edit: d => d with { Language = "schinese" }),
            Depot(4, edit: d => d with { Language = "french" }));

        Assert.Equal([1u, 3u], Ids(result));
        Assert.Equal("schinese", result.Language);
    }

    [Fact]
    public void EnglishIsInstalledWhenNoDepotHasTheWantedLanguage()
    {
        var result = Choose(
            "koreana",
            Depot(1),
            Depot(2, edit: d => d with { Language = "english" }),
            Depot(3, edit: d => d with { Language = "french" }));

        Assert.Equal([1u, 2u], Ids(result));
        Assert.Equal("english", result.Language);
    }

    [Fact]
    public void ALanguageDepotThatAnotherRuleLeavesOutDoesNotCountAsTheWantedOne()
    {
        var result = Choose(
            "french",
            Depot(1),
            Depot(2, edit: d => d with { Language = "french", IsLowViolence = true }),
            Depot(3, edit: d => d with { Language = "english" }));

        Assert.Equal([1u, 3u], Ids(result));
        Assert.Equal("english", result.Language);
    }

    [Fact]
    public void LanguagesAreComparedIgnoringCase()
    {
        var result = Choose("SChinese", Depot(1, edit: d => d with { Language = "schinese" }), Depot(2, edit: d => d with { Language = "English" }));

        Assert.Equal([1u], Ids(result));
    }

    [Fact]
    public void TheWantedLanguageIsKeptWhenNoDepotHasALanguage()
    {
        var result = Choose("german", Depot(1));

        Assert.Equal("german", result.Language);
    }

    [Fact]
    public void TheDepotsKeepTheOrderOfTheApp() =>
        Assert.Equal([5u, 2u, 9u], Ids(Choose(Depot(5), Depot(2), Depot(9))));

    [Fact]
    public void ADepotThatCameTwiceCountsOnce() =>
        Assert.Equal([1u, 2u], Ids(Choose(Depot(1), Depot(2), Depot(1, manifest: 7))));

    [Fact]
    public void TheTotalIsUnknownWhenAnyChosenSizeIsUnknown()
    {
        var result = Choose(Depot(1, size: 5), Depot(2, size: null));

        Assert.Null(result.TotalSize);
        Assert.Equal(5UL, result.Depots[0].Size);
        Assert.Null(result.Depots[1].Size);
    }

    [Fact]
    public void ASizeOfADepotThatIsLeftOutDoesNotMakeTheTotalUnknown()
    {
        var result = Choose(Depot(1, size: 5), Depot(2, size: null, edit: d => d with { IsWindows = false }));

        Assert.Equal(5UL, result.TotalSize);
    }

    [Fact]
    public void TheTotalIsUnknownWhenTheSizesDoNotFit() =>
        Assert.Null(Choose(Depot(1, size: ulong.MaxValue), Depot(2, size: 1)).TotalSize);

    [Fact]
    public void ASizeOfZeroIsASize() =>
        Assert.Equal(0UL, Choose(Depot(1, size: 0)).TotalSize);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AnAppWithoutAFolderNameCannotBeInstalled(string? folder)
    {
        var result = Choose(Depot(1), folder: folder);

        Assert.False(result.CanInstall);
        Assert.Equal(DepotChoiceProblem.NoFolderName, result.Problem);
        Assert.Empty(result.Depots);
        Assert.Null(result.TotalSize);
    }

    [Fact]
    public void AnAppWhoseFolderNameIsNotPlainCannotBeInstalled()
    {
        var result = Choose(Depot(1), folder: "a/b");

        Assert.Equal(DepotChoiceProblem.FolderNameNotPlain, result.Problem);
        Assert.Empty(result.Depots);
    }

    [Fact]
    public void AnAppWithoutADepotToInstallCannotBeInstalled()
    {
        var result = Choose(Depot(1, manifest: null));

        Assert.Equal(DepotChoiceProblem.NoDepot, result.Problem);
        Assert.False(result.CanInstall);
    }

    [Fact]
    public void AnAppWithoutDepotsCannotBeInstalled() =>
        Assert.Equal(DepotChoiceProblem.NoDepot, Choose().Problem);

    [Fact]
    public void ThePlainNameCheckIsAskedOnlyWithAFolderName()
    {
        var asked = new List<string>();
        _ = DepotChoice.Choose(App(null, [Depot(1)]), "english", name => { asked.Add(name); return true; });
        _ = DepotChoice.Choose(App("Folder", [Depot(1)]), "english", name => { asked.Add(name); return true; });

        Assert.Equal(["Folder"], asked);
    }

    private static DepotChoiceResult Choose(params SteamAppDepot[] depots) => Choose("english", depots);

    private static DepotChoiceResult Choose(string language, params SteamAppDepot[] depots) =>
        DepotChoice.Choose(App("Lantern Test App", depots), language, s_plain);

    private static DepotChoiceResult Choose(SteamAppDepot depot, string? folder) =>
        DepotChoice.Choose(App(folder, [depot]), "english", s_plain);

    private static SteamOwnedApp App(string? folder, IReadOnlyList<SteamAppDepot> depots) =>
        new(AppId, "Lantern Test App", "game", folder, 100, depots);

    // A depot that passes every rule, with the ID AppId + number and the manifest 1000 + number.
    private static SteamAppDepot Depot(
        uint number,
        ulong? manifest = 0,
        ulong? size = 10,
        uint contentApp = AppId,
        Func<SteamAppDepot, SteamAppDepot>? edit = null)
    {
        var depot = new SteamAppDepot(AppId + number, contentApp, manifest is null ? null : (manifest == 0 ? 1000 + number : manifest), size)
        {
            IsOwned = true,
            IsWindows = true,
        };
        return edit is null ? depot : edit(depot);
    }

    private static uint[] Ids(DepotChoiceResult result) =>
        [.. result.Depots.Select(depot => depot.Version.DepotId - AppId)];

    private static void AssertOnly(uint[] expected, params SteamAppDepot[] depots) =>
        Assert.Equal(expected, Ids(Choose(depots)));
}
