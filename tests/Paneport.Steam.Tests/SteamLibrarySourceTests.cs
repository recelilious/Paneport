// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;
using Paneport.Steam.Apps;
using Paneport.Steam.Library;
using Paneport.Steam.Ports;
using Paneport.Steam.Session;
using Paneport.Steam.Tests.Fakes;
using Xunit;
using static Paneport.Steam.Tests.Fakes.LibrarySamples;
using static Paneport.Steam.Tests.Fakes.SyntheticContent;

namespace Paneport.Steam.Tests;

// S7.1.1: the library source over fake product information: which licenses give titles, the
// batches of at most 100 with their access tokens, which apps are listed and with which depot
// fields, the apps that Steam leaves out, GetAppAsync, failures and what reaches the log
// (library-and-downloads.md sections 3 and 4).
public sealed class SteamLibrarySourceTests : IDisposable
{
    private const uint App = FirstApp;
    private const uint Depot = FirstDepot;
    private const uint Package = FirstPackage;

    private readonly SteamTestKit _kit = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _kit.Dispose();

    [Fact]
    public async Task ListsAnOwnedAppWithItsInformation()
    {
        await OwnAsync(Package, [App], [Depot]);
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", "Game", "lantern-test", 4242, null, Depot(Depot, osarch: "64", language: "english", manifest: 7_000_000_001, size: 5000));

        var snapshot = await _kit.Library.GetLibraryAsync(Token);

        Assert.Equal(0, snapshot.Unreadable);
        var app = Assert.Single(snapshot.Apps);
        Assert.Equal((App, "Lantern Test App", "game", "lantern-test", (uint?)4242), (app.AppId, app.Name, app.Type, app.InstallFolder, app.BuildId));
        var depot = Assert.Single(app.Depots);
        Assert.Equal((Depot, App, (ulong?)7_000_000_001, (ulong?)5000), (depot.DepotId, depot.ContentAppId, depot.ManifestId, depot.Size));
        Assert.True(depot.IsOwned);
        Assert.True(depot.IsWindows);
        Assert.Equal(64, depot.Architecture);
        Assert.Equal("english", depot.Language);
        Assert.Null(depot.DlcAppId);
        Assert.False(depot.IsLowViolence);
        Assert.False(depot.IsSharedInstall);
    }

    [Fact]
    public async Task NamesTheCoverOfAnAppAndCountsTheAppsThatHaveOne()
    {
        await OwnAsync(Package, [App, App + 1], [Depot, Depot + 1]);
        var covered = LibrarySamples.App("Lantern Test App", depots: Depot(Depot, manifest: 1));
        var common = SyntheticContent.Section(
            "common",
            [
                .. covered["common"]!.Children,
                SyntheticContent.Section(
                    "library_assets_full",
                    SyntheticContent.Section(
                        "library_capsule",
                        SyntheticContent.Section("image", SyntheticContent.Value("english", "cover.jpg")))),
            ]);
        _kit.Apps.Infos[App] = SyntheticContent.Section("appinfo", common, covered["depots"]!);
        _kit.Apps.Infos[App + 1] = LibrarySamples.App("Lantern Bare", depots: Depot(Depot + 1, manifest: 1));

        var snapshot = await _kit.Library.GetLibraryAsync(Token);

        Assert.Equal(["cover.jpg", null], snapshot.Apps.OrderBy(app => app.AppId).Select(app => app.Cover));
        var line = Assert.Single(
            _kit.AppLog.Lines, line => line.Message.StartsWith("Read the library: ", StringComparison.Ordinal)).Message;
        Assert.EndsWith(" of them not fetched. 1 of the apps name a cover.", line, StringComparison.Ordinal);
        Assert.DoesNotContain("cover.jpg", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AppTypesAreLowercasedAndAnUnknownTypeIsEmpty()

    {
        await OwnAsync(Package, [App, App + 1, App + 2], [Depot, Depot + 1, Depot + 2]);
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Tool", "Tool", "tool", 1, null, Depot(Depot, manifest: 1));
        _kit.Apps.Infos[App + 1] = LibrarySamples.App("Lantern Demo", "DEMO", "demo", 1, null, Depot(Depot + 1, manifest: 1));
        var untyped = LibrarySamples.App("Lantern Odd", "x", "odd", 1, null, Depot(Depot + 2, manifest: 1));
        _kit.Apps.Infos[App + 2] = SyntheticContent.Section("appinfo", SyntheticContent.Section("common", SyntheticContent.Value("name", "Lantern Odd")), untyped["depots"]!);

        var snapshot = await _kit.Library.GetLibraryAsync(Token);

        Assert.Equal(["tool", "demo", string.Empty], snapshot.Apps.OrderBy(app => app.AppId).Select(app => app.Type));
    }

    [Fact]
    public async Task OnlyLicensesThatCountGivePackages()
    {
        var own = _kit.Samples.AccountNumber;
        _kit.Apps.Packages[Package] = Package_(Package, App, Depot);
        await SteamLogOnWithLicensesAsync(
            License(Package, 11),
            License(Package + 1, 12, owner: own + 1),
            License(Package + 2, 13, flags: SteamLicenseFlags.Borrowed),
            License(Package + 3, 14, flags: SteamLicenseFlags.Unusable),
            License(Package + 4, 15, owner: own));
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", depots: Depot(Depot, manifest: 1));

        await _kit.Library.GetLibraryAsync(Token);

        var asked = Assert.Single(_kit.Apps.PackageBatches);
        Assert.Equal([(Package, 11UL), (Package + 4, 15UL)], asked.Select(request => (request.Id, request.AccessToken)));
    }

    [Fact]
    public async Task AnAppOfAnUnusableLicenseIsNotInTheLibrary()
    {
        _kit.Apps.Packages[Package] = Package_(Package, App, Depot);
        await SteamLogOnWithLicensesAsync(License(Package, flags: SteamLicenseFlags.Unusable));
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", depots: Depot(Depot, manifest: 1));

        var snapshot = await _kit.Library.GetLibraryAsync(Token);

        Assert.Empty(snapshot.Apps);
        Assert.Empty(_kit.Apps.PackageBatches.SelectMany(batch => batch));
    }

    [Fact]
    public async Task AnAppWithoutAnOwnedDepotIsLeftOut()
    {
        await OwnAsync(Package, [App], [Depot + 99]);
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", depots: Depot(Depot, manifest: 1));

        var snapshot = await _kit.Library.GetLibraryAsync(Token);

        Assert.Empty(snapshot.Apps);
        Assert.Equal(0, snapshot.Unreadable);
    }

    [Fact]
    public async Task TheLogCountsThePackagesWithoutAnAnswerAndTheAppsThatAreLeftOut()
    {
        _kit.Apps.Packages[Package] = LibrarySamples.Package(Package, [App, App + 1, App + 2], [Depot]);
        _kit.Apps.Packages[Package + 1] = LibrarySamples.Package(Package + 1, [], []);
        await SteamLogOnWithLicensesAsync(License(Package), License(Package + 1), License(Package + 2));
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", depots: Depot(Depot, manifest: 1));
        _kit.Apps.Infos[App + 1] = LibrarySamples.App("Lantern Mac", appOsList: "macos", depots: Depot(Depot + 1, oslist: "macos", manifest: 1));
        _kit.Apps.Infos[App + 2] = LibrarySamples.App("Lantern Tool", "Tool", depots: Depot(Depot + 2, manifest: 1));

        var snapshot = await _kit.Library.GetLibraryAsync(Token);

        Assert.Equal(App, Assert.Single(snapshot.Apps).AppId);
        var lines = _kit.AppLog.Lines.Select(line => line.Message).ToList();
        Assert.Contains("Read 3 packages of 3 licenses: 3 apps, 1 depots. Steam described 2 of the packages, 1 of them without an app.", lines);
        Assert.Contains(
            "Left out 2 owned apps: 1 without a Windows depot, 1 of them games, and 1 whose Windows depots no package holds, 0 of them games.",
            lines);
    }

    [Fact]
    public async Task AMacOsOnlyAppIsLeftOutAndAnAppOsListDecidesDepotsWithoutOne()
    {
        await OwnAsync(Package, [App, App + 1, App + 2], [Depot, Depot + 1, Depot + 2]);
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Mac", appOsList: "macos", depots: Depot(Depot, oslist: "macos", manifest: 1));
        _kit.Apps.Infos[App + 1] = LibrarySamples.App("Lantern Mac Too", appOsList: "macos", depots: Depot(Depot + 1, oslist: null, manifest: 1));
        _kit.Apps.Infos[App + 2] = LibrarySamples.App("Lantern Everywhere", appOsList: "windows,macos", depots: Depot(Depot + 2, oslist: null, manifest: 1));

        var snapshot = await _kit.Library.GetLibraryAsync(Token);

        var app = Assert.Single(snapshot.Apps);
        Assert.Equal(App + 2, app.AppId);
        Assert.True(app.Depots[0].IsWindows);
    }

    [Fact]
    public async Task AppsWithNoListOfTheirOwnHoldWindowsContent()
    {
        await OwnAsync(Package, [App], [Depot]);
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", depots: Depot(Depot, oslist: null, manifest: 1));

        var snapshot = await _kit.Library.GetLibraryAsync(Token);

        Assert.True(Assert.Single(snapshot.Apps).Depots[0].IsWindows);
    }

    [Fact]
    public async Task EveryDepotIsGivenWithItsFieldsWhateverItHolds()
    {
        await OwnAsync(Package, [App], [Depot, Depot + 1, Depot + 2, Depot + 3, Depot + 5]);
        _kit.Apps.Infos[App] = LibrarySamples.App(
            "Lantern Test App",
            depots:
            [
                Depot(Depot, osarch: "32", manifest: 1),
                Depot(Depot + 1, osarch: "64", language: "SChinese", lowViolence: true, manifest: 2),
                Depot(Depot + 2, dlcAppId: App + 50, manifest: 3),
                Depot(Depot + 3, oslist: "macos", manifest: 4),
                Depot(Depot + 4, manifest: 5),
                Depot(Depot + 5, osarch: "arm", manifest: 6),
            ]);

        var depots = Assert.Single((await _kit.Library.GetLibraryAsync(Token)).Apps).Depots;

        Assert.Equal([Depot, Depot + 1, Depot + 2, Depot + 3, Depot + 4, Depot + 5], depots.Select(depot => depot.DepotId));
        Assert.Equal(32, depots[0].Architecture);
        Assert.Equal((64, "schinese", true), (depots[1].Architecture, depots[1].Language, depots[1].IsLowViolence));
        Assert.Equal(App + 50, depots[2].DlcAppId);
        Assert.False(depots[3].IsWindows);
        Assert.False(depots[4].IsOwned);
        Assert.Null(depots[5].Architecture);
    }

    [Fact]
    public async Task TheOlderManifestFormGivesTheIdAndTheMaxSize()
    {
        await OwnAsync(Package, [App], [Depot, Depot + 1]);
        _kit.Apps.Infos[App] = LibrarySamples.App(
            "Lantern Test App",
            depots: [Depot(Depot, manifest: 8_000_000_001, oldForm: true, maxSize: 2048), Depot(Depot + 1, manifest: 8_000_000_002, size: 100, maxSize: 999)]);

        var depots = Assert.Single((await _kit.Library.GetLibraryAsync(Token)).Apps).Depots;

        Assert.Equal((8_000_000_001UL, (ulong?)2048), (depots[0].ManifestId!.Value, depots[0].Size));
        Assert.Equal((8_000_000_002UL, (ulong?)100), (depots[1].ManifestId!.Value, depots[1].Size));
    }

    [Fact]
    public async Task ADepotWithoutAManifestHasNoManifestAndNoSizeUnlessItGivesOne()
    {
        await OwnAsync(Package, [App], [Depot, Depot + 1]);
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", depots: [Depot(Depot), Depot(Depot + 1, maxSize: 77)]);

        var depots = Assert.Single((await _kit.Library.GetLibraryAsync(Token)).Apps).Depots;

        Assert.Equal((null, null), (depots[0].ManifestId, depots[0].Size));
        Assert.Equal((null, (ulong?)77), (depots[1].ManifestId, depots[1].Size));
    }

    [Fact]
    public async Task ADepotTakenFromAnotherAppGetsItsManifestFromThere()
    {
        const uint Other = App + 500;
        await OwnAsync(Package, [App], [Depot, Depot + 1]);
        _kit.Apps.Infos[App] = LibrarySamples.App(
            "Lantern Test App",
            depots: [Depot(Depot, fromApp: Other), Depot(Depot + 1, fromApp: Other, sharedInstall: true)]);
        _kit.Apps.Infos[Other] = LibrarySamples.App("Lantern Base", depots: [Depot(Depot, manifest: 9_000_000_001, size: 321), Depot(Depot + 1, manifest: 9_000_000_002)]);

        var depots = Assert.Single((await _kit.Library.GetLibraryAsync(Token)).Apps).Depots;

        Assert.Equal((Other, (ulong?)9_000_000_001, (ulong?)321), (depots[0].ContentAppId, depots[0].ManifestId, depots[0].Size));
        Assert.True(depots[0].IsOwned);
        Assert.Equal((App, (ulong?)null), (depots[1].ContentAppId, depots[1].ManifestId));
        Assert.True(depots[1].IsSharedInstall);
        Assert.Equal([Other], _kit.Apps.AppBatches[^1].Select(request => request.Id));
    }

    [Fact]
    public async Task ADepotTakenFromAnAppThatSteamLeavesOutHasNoManifest()
    {
        await OwnAsync(Package, [App], [Depot]);
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", depots: Depot(Depot, fromApp: App + 500));

        var depot = Assert.Single(Assert.Single((await _kit.Library.GetLibraryAsync(Token)).Apps).Depots);

        Assert.Equal((App + 500, (ulong?)null), (depot.ContentAppId, depot.ManifestId));
    }

    // An app with the given config section beside its install folder.
    private static KeyValueNode WithKeys(KeyValueNode app, params string[] names) =>
        Section(
            "appinfo",
            [
                .. app.Children.Where(child => child.Name != "config"),
                Section("config", [Value("installdir", "lantern-test"), .. names.Select(name => Value(name, "x"))]),
            ]);

    // The keys of an app that a depot comes from count for the title, but only for a depot that the
    // title may install from there.
    [Theory]
    [InlineData("found", "Found", "NotFound", "Found")]
    [InlineData("no token", "Found", "NotRead", "NotRead")]
    [InlineData("left out", "Found", "NotRead", "NotRead")]
    [InlineData("shared", "Found", "NotFound", "NotFound")]
    [InlineData("not owned", "Found", "NotFound", "NotFound")]
    public async Task TheKeysOfAnAppThatADepotComesFromCountForTheTitle(string other, string publicKey, string checkGuid, string checkGuids)
    {
        const uint Other = App + 500;
        await OwnAsync(Package, [App], other == "not owned" ? [Depot] : [Depot, Depot + 1]);
        _kit.Apps.Infos[App] = WithKeys(
            LibrarySamples.App(
                "Lantern Test App",
                depots: [Depot(Depot, manifest: 1), Depot(Depot + 1, fromApp: Other, sharedInstall: other == "shared")]),
            "cegpublickey");
        if (other != "left out")
        {
            _kit.Apps.Infos[Other] = WithKeys(LibrarySamples.App("Lantern Base", depots: Depot(Depot + 1, manifest: 2)), "checkguids");
        }

        if (other == "no token")
        {
            _kit.Apps.MissingToken.Add(Other);
            _kit.Apps.Infos[Other] = WithKeys(LibrarySamples.App("Lantern Base", depots: Depot(Depot + 1, manifest: 2)));
        }

        var facts = Assert.Single((await _kit.Library.GetLibraryAsync(Token)).Apps).Facts!;

        Assert.Equal((publicKey, checkGuid, checkGuids), (facts.Keys.CegPublicKey.ToString(), facts.Keys.CheckGuid.ToString(), facts.Keys.CheckGuids.ToString()));
    }

    [Fact]
    public async Task AnAppCarriesWhatItsInformationSaysAlsoWhenItIsReadAlone()
    {
        await OwnAsync(Package, [App], [Depot]);
        _kit.Apps.MissingToken.Add(App);
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", depots: Depot(Depot, manifest: 1));

        var listed = Assert.Single((await _kit.Library.GetLibraryAsync(Token)).Apps).Facts!;
        var alone = (await _kit.Library.GetAppAsync(App, Token))!.Facts!;

        Assert.All([listed, alone], facts =>
        {
            Assert.True(facts.MissingToken);
            Assert.True(facts.HasConfig);
            Assert.Equal(SteamCegKeys.NotRead, facts.Keys);
            Assert.Empty(facts.Launch);
        });
    }

    [Fact]
    public async Task AnAppThatSteamLeavesOutIsCountedAsUnreadable()
    {
        await OwnAsync(Package, [App, App + 1], [Depot, Depot + 1]);
        _kit.Apps.Infos[App + 1] = LibrarySamples.App("Lantern Test App", depots: Depot(Depot + 1, manifest: 1));

        var snapshot = await _kit.Library.GetLibraryAsync(Token);

        Assert.Equal(1, snapshot.Unreadable);
        Assert.Equal([App + 1], snapshot.Apps.Select(app => app.AppId));
    }

    [Fact]
    public async Task AppsWhoseInformationCouldNotBeFetchedAreCountedApart()
    {
        await OwnAsync(Package, [App, App + 1, App + 2], [Depot, Depot + 1, Depot + 2]);
        _kit.Apps.NotFetched.Add(App);
        _kit.Apps.Infos[App + 1] = LibrarySamples.App("Lantern Test App", depots: Depot(Depot + 1, manifest: 1));

        var snapshot = await _kit.Library.GetLibraryAsync(Token);

        Assert.Equal(2, snapshot.Unreadable);
        Assert.Equal([App], snapshot.NotFetched);
        Assert.Equal([App + 1], snapshot.Apps.Select(app => app.AppId));
        Assert.Contains(_kit.AppLog.Lines, line => line.Message.Contains("2 unreadable, 1 of them not fetched", StringComparison.Ordinal));
    }

    // Without the other app's manifest the title would look like one with nothing to install.
    [Fact]
    public async Task AnAppWithADepotOfAnAppThatCouldNotBeFetchedIsCountedToo()
    {
        await OwnAsync(Package, [App, App + 1], [Depot, Depot + 1]);
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", depots: Depot(Depot, fromApp: App + 500));
        _kit.Apps.Infos[App + 1] = LibrarySamples.App("Lantern Demo", depots: Depot(Depot + 1, manifest: 1));
        _kit.Apps.NotFetched.Add(App + 500);

        var snapshot = await _kit.Library.GetLibraryAsync(Token);

        Assert.Equal(1, snapshot.Unreadable);
        Assert.Equal([App], snapshot.NotFetched);
        Assert.Equal([App + 1], snapshot.Apps.Select(app => app.AppId));
        await AssertNotFetchedAsync(App);
    }

    [Fact]
    public async Task AskingForAnAppThatCouldNotBeFetchedSaysSoInsteadOfNotListed()
    {
        await OwnAsync(Package, [App], [Depot]);
        _kit.Apps.NotFetched.Add(App);

        await AssertNotFetchedAsync(App);

        _kit.Apps.NotFetched.Clear();
        Assert.Null(await _kit.Library.GetAppAsync(App, Token));
    }

    [Fact]
    public async Task OddInformationNeverThrowsAndLeavesTheAppOut()
    {
        await OwnAsync(Package, [App, App + 1, App + 2, App + 3], [Depot, Depot + 1, Depot + 2, Depot + 3]);
        _kit.Apps.Infos[App] = SyntheticContent.Value("appinfo", "text where a section is expected");
        _kit.Apps.Infos[App + 1] = SyntheticContent.Section("appinfo", SyntheticContent.Value("common", "text"), SyntheticContent.Value("depots", "text"));
        _kit.Apps.Infos[App + 2] = SyntheticContent.Section("appinfo");
        _kit.Apps.Infos[App + 3] = LibrarySamples.App(
            "Lantern Odd",
            build: null,
            depots:
            [
                SyntheticContent.Section("99999999999", SyntheticContent.Value("sharedinstall", "1")),
                SyntheticContent.Section(Depot.ToString(System.Globalization.CultureInfo.InvariantCulture) + "0", SyntheticContent.Value("dlcappid", "99999999999")),
                SyntheticContent.Value("notadepot", "1"),
                SyntheticContent.Section(
                    (Depot + 3).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    SyntheticContent.Section("manifests", SyntheticContent.Section("public", SyntheticContent.Value("gid", "99999999999999999999999"), SyntheticContent.Value("size", "-5"))),
                    SyntheticContent.Value("maxsize", "text")),
            ]);

        var snapshot = await _kit.Library.GetLibraryAsync(Token);

        Assert.Equal(3, snapshot.Unreadable);
        var app = Assert.Single(snapshot.Apps);
        Assert.Equal(App + 3, app.AppId);
        Assert.Null(app.BuildId);
        var depot = Assert.Single(app.Depots);
        Assert.Equal((Depot + 3, (ulong?)null, (ulong?)null), (depot.DepotId, depot.ManifestId, depot.Size));
    }

    [Fact]
    public async Task AnAppWithoutANameOrAnInstallFolderStillReads()
    {
        await OwnAsync(Package, [App], [Depot]);
        _kit.Apps.Infos[App] = SyntheticContent.Section("appinfo", SyntheticContent.Section("depots", Depot(Depot, manifest: 1)));

        var app = Assert.Single((await _kit.Library.GetLibraryAsync(Token)).Apps);

        Assert.Equal($"App {App}", app.Name);
        Assert.Null(app.InstallFolder);
        Assert.Null(app.BuildId);
    }

    [Fact]
    public async Task PackagesAndAppsAreReadInBatchesOfAHundredWithTheirTokens()
    {
        const int Count = 250;
        var packages = Enumerable.Range(0, Count).Select(i => Package + (uint)i).ToList();
        var apps = Enumerable.Range(0, Count).Select(i => App + (uint)i).ToList();
        var licenses = new List<SteamLicense>();
        for (var i = 0; i < Count; i++)
        {
            _kit.Apps.Packages[packages[i]] = Package_(packages[i], apps[i], Depot + (uint)i);
            licenses.Add(License(packages[i], 1000 + (ulong)i));
            _kit.Apps.Infos[apps[i]] = LibrarySamples.App("Lantern App " + i, depots: Depot(Depot + (uint)i, manifest: 1));
            _kit.Apps.AppTokens[apps[i]] = 5000 + (ulong)i;
        }

        await SteamLogOnWithLicensesAsync([.. licenses]);

        var snapshot = await _kit.Library.GetLibraryAsync(Token);

        Assert.Equal(Count, snapshot.Apps.Count);
        Assert.Equal([100, 100, 50], _kit.Apps.PackageBatches.Select(batch => batch.Count));
        Assert.All(_kit.Apps.PackageBatches.SelectMany(batch => batch), request => Assert.Equal(1000UL + (request.Id - Package), request.AccessToken));
        Assert.Equal([100, 100, 50], _kit.Apps.AppBatches.Select(batch => batch.Count));
        Assert.Equal([100, 100, 50], _kit.Apps.TokenBatches.Select(batch => batch.Count));
        Assert.All(_kit.Apps.AppBatches.SelectMany(batch => batch), request => Assert.Equal(5000UL + (request.Id - App), request.AccessToken));
    }

    [Fact]
    public async Task ASecondLicenseOfAPackageIsAskedForOnce()
    {
        _kit.Apps.Packages[Package] = Package_(Package, App, Depot);
        await SteamLogOnWithLicensesAsync(License(Package, 3), License(Package, 9));
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", depots: Depot(Depot, manifest: 1));

        await _kit.Library.GetLibraryAsync(Token);

        var request = Assert.Single(Assert.Single(_kit.Apps.PackageBatches));
        Assert.Equal((Package, 9UL), (request.Id, request.AccessToken));
    }

    [Fact]
    public async Task TheLibrarySourceForwardsTheChangeOfTheLicenses()
    {
        await _kit.LogOnAsync();
        var changes = 0;
        _kit.Library.LicensesChanged += (_, _) => Interlocked.Increment(ref changes);

        _kit.SendLicenses(SteamTestKit.Own(Package));
        _kit.SendLicenses(SteamTestKit.Own(Package), SteamTestKit.Own(Package + 1));
        _kit.SendLicenses(SteamTestKit.Own(Package));

        await SteamTestKit.Until(() => Volatile.Read(ref changes) == 2, "the two changes after the logon's own list");
    }

    [Fact]
    public async Task ASyncAsksAgainForPackagesThatSteamLeftOut()
    {
        _kit.Apps.Packages[Package] = Package_(Package, App, Depot);
        await SteamLogOnWithLicensesAsync(License(Package), License(Package + 1));
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", depots: Depot(Depot, manifest: 1));
        _kit.Apps.Infos[App + 1] = LibrarySamples.App("Lantern Late App", depots: Depot(Depot + 1, manifest: 1));
        Assert.Single((await _kit.Library.GetLibraryAsync(Token)).Apps);

        _kit.Apps.Packages[Package + 1] = Package_(Package + 1, App + 1, Depot + 1);

        Assert.Equal(2, (await _kit.Library.GetLibraryAsync(Token)).Apps.Count);
    }

    [Fact]
    public async Task ASyncAfterAChangeReadsTheNewPackages()
    {
        await OwnAsync(Package, [App], [Depot]);
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", depots: Depot(Depot, manifest: 1));
        await _kit.Library.GetLibraryAsync(Token);
        await _kit.Library.GetLibraryAsync(Token);
        Assert.Single(_kit.Apps.PackageBatches);

        _kit.Apps.Packages[Package + 1] = Package_(Package + 1, App + 1, Depot + 1);
        _kit.Apps.Infos[App + 1] = LibrarySamples.App("Lantern Second", depots: Depot(Depot + 1, manifest: 1));
        _kit.SendLicenses(SteamTestKit.Own(Package), SteamTestKit.Own(Package + 1));
        await SteamTestKit.Until(() => _kit.Session.LastLicenses!.Count == 2, "the new list");
        var snapshot = await _kit.Library.GetLibraryAsync(Token);

        Assert.Equal([App, App + 1], snapshot.Apps.Select(app => app.AppId).Order());
        Assert.Equal(2, _kit.Apps.PackageBatches.Count);
    }

    [Fact]
    public async Task GetAppRereadsOneAppAndKeepsThePackagesItKnows()
    {
        await OwnAsync(Package, [App], [Depot]);
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", depots: Depot(Depot, manifest: 11));
        await _kit.Library.GetLibraryAsync(Token);
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", depots: Depot(Depot, manifest: 12));

        var app = await _kit.Library.GetAppAsync(App, Token);

        Assert.Equal(12UL, app!.Depots[0].ManifestId);
        Assert.Single(_kit.Apps.PackageBatches);
        Assert.Equal([App], _kit.Apps.AppBatches[^1].Select(request => request.Id));
    }

    [Fact]
    public async Task GetAppReadsThePackagesWhenItKnowsNone()
    {
        await OwnAsync(Package, [App], [Depot]);
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", depots: Depot(Depot, manifest: 11));

        var app = await _kit.Library.GetAppAsync(App, Token);

        Assert.NotNull(app);
        Assert.Single(_kit.Apps.PackageBatches);
    }

    [Fact]
    public async Task GetAppIsNullForAnAppTheAccountDoesNotOwnOrThatSteamLeavesOut()
    {
        await OwnAsync(Package, [App, App + 1], [Depot, Depot + 1]);
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Mac", depots: Depot(Depot, oslist: "macos", manifest: 1));

        Assert.Null(await _kit.Library.GetAppAsync(App + 7, Token));
        Assert.Null(await _kit.Library.GetAppAsync(App, Token));
        Assert.Null(await _kit.Library.GetAppAsync(App + 1, Token));
    }

    [Fact]
    public async Task TheLibraryNeedsALogon()
    {
        var exception = await Assert.ThrowsAsync<SteamStepException>(() => _kit.Library.GetLibraryAsync(Token));

        Assert.Equal("Sign in first.", exception.Message);
    }

    [Fact]
    public async Task AFailureOfSteamStaysAStepFailureWithItsPlainMessage()
    {
        await OwnAsync(Package, [App], [Depot]);
        _kit.Apps.Failure = new SteamStepException("Steam did not answer in time. Try the step again.");

        var exception = await Assert.ThrowsAsync<SteamStepException>(() => _kit.Library.GetLibraryAsync(Token));

        Assert.Equal("Steam did not answer in time. Try the step again.", exception.Message);
    }

    [Fact]
    public async Task AnyOtherFailureBecomesAStepFailureThatNamesNothing()
    {
        await OwnAsync(Package, [App], [Depot]);
        _kit.Apps.Failure = new InvalidOperationException(_kit.Samples.AccountName);

        var exception = await Assert.ThrowsAsync<SteamStepException>(() => _kit.Library.GetLibraryAsync(Token));
        var second = await Assert.ThrowsAsync<SteamStepException>(() => _kit.Library.GetAppAsync(App, Token));

        Assert.DoesNotContain(_kit.Samples.AccountName, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_kit.Samples.AccountName, second.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_kit.AppLog.Lines, line => line.Message.Contains(_kit.Samples.AccountName, StringComparison.Ordinal));
        Assert.Contains(_kit.AppLog.Lines, line => line.Message.Contains(nameof(InvalidOperationException), StringComparison.Ordinal));
    }

    [Fact]
    public async Task ACancelledSyncStaysACancel()
    {
        await OwnAsync(Package, [App], [Depot]);
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _kit.Library.GetLibraryAsync(cancel.Token));
    }

    [Fact]
    public async Task TheLogHoldsCountsOnly()
    {
        await OwnAsync(Package, [App], [Depot]);
        _kit.Apps.Infos[App] = LibrarySamples.App("Lantern Test App", installDir: "lantern-test-folder", depots: Depot(Depot, manifest: 7_000_000_001));
        _kit.Apps.AppTokens[App] = 987_654_321_012;

        await _kit.Library.GetLibraryAsync(Token);
        await _kit.Library.GetAppAsync(App, Token);

        var text = string.Join('\n', _kit.AppLog.Lines.Select(line => line.Message));
        Assert.Contains("1 owned apps", text, StringComparison.Ordinal);
        foreach (var forbidden in new[] { "Lantern", "lantern-test-folder", "987654321012", _kit.Samples.AccountName, _kit.Samples.AccountNumberText, _kit.Samples.SteamId64 })
        {
            Assert.DoesNotContain(forbidden, text, StringComparison.Ordinal);
        }
    }

    // What the third round of the Dock test compares with: whether the licenses hold app 7, and its
    // name.
    [Theory]
    [InlineData(true, "Steam Client", true, true)]
    [InlineData(true, "Steam", true, false)]
    [InlineData(false, "Steam Client", null, true)]
    [InlineData(true, null, true, null)]
    public async Task TheKnownAppIsLookedAt(bool owned, string? name, bool? isOwned, bool? hasName)
    {
        await OwnAsync(Package, owned ? [DockKnownAppLook.AppId] : [App], [Depot]);
        if (name is not null)
        {
            _kit.Apps.Infos[DockKnownAppLook.AppId] = Section("appinfo", Section("common", Value("name", name)));
        }

        var look = new DockKnownAppLook((SteamLibrarySource)_kit.Library, _kit.Apps, _kit.AppLog);

        Assert.Equal(new DockKnownApp(isOwned, hasName), await look.LookAsync(Token));
    }

    [Fact]
    public async Task AKnownAppThatCannotBeAskedIsNotKnownAndOnlyTheKindOfTheFaultIsLogged()
    {
        _kit.Apps.AppInfoFailure = new InvalidOperationException("Lantern secret");
        var look = new DockKnownAppLook((SteamLibrarySource)_kit.Library, _kit.Apps, _kit.AppLog);

        Assert.Equal(new DockKnownApp(null, null), await look.LookAsync(Token));
        Assert.Contains(_kit.AppLog.Lines, line => line.Message.EndsWith("InvalidOperationException.", StringComparison.Ordinal));
        Assert.DoesNotContain(_kit.AppLog.Lines, line => line.Message.Contains("Lantern", StringComparison.Ordinal));
    }

    private static PackageContent Package_(uint package, uint app, uint depot) => LibrarySamples.Package(package, [app], [depot]);

    private async Task AssertNotFetchedAsync(uint appId)
    {
        var failure = await Assert.ThrowsAsync<SteamStepException>(() => _kit.Library.GetAppAsync(appId, Token));
        Assert.Equal(AppInfoBatch.NotFetchedMessage, failure.Message);
    }

    // Logs on and sends one counting license for a package that holds the given apps and depots.
    private async Task OwnAsync(uint package, uint[] apps, uint[] depots)
    {
        _kit.Apps.Packages[package] = LibrarySamples.Package(package, apps, depots);
        await SteamLogOnWithLicensesAsync(License(package));
    }

    private async Task SteamLogOnWithLicensesAsync(params SteamLicense[] licenses)
    {
        await _kit.LogOnAsync();
        _kit.SendLicenses(licenses);
        await SteamTestKit.Until(() => _kit.Session.LastLicenses is not null, "the licenses");
    }
}
