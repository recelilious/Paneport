// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Steam.Apps;
using Paneport.Steam.Ports;
using Paneport.Steam.Tests.Fakes;
using Paneport.Tests.Shared;
using Xunit;
using static Paneport.Steam.Tests.Fakes.SyntheticContent;

namespace Paneport.Steam.Tests;

// S2.3.4, on synthetic data: the Windows depots and their sizes are found, and missing sections
// are reported, not thrown (steam-service.md section 6).
public sealed class AppInfoReaderTests
{
    [Fact]
    public void FindsTheWindowsDepotsWithTheirSizes()
    {
        var info = AppInfoReader.Read(AppId, AppInfo());

        Assert.Equal("Lantern Test App", info.Name);
        Assert.Equal([WindowsDepot, OlderWindowsDepot], info.WindowsDepots.Select(depot => depot.DepotId));
        var windows = info.WindowsDepots[0];
        Assert.Equal("Lantern Test App Content", windows.Name);
        Assert.Equal(1_048_576UL, windows.Size);
        Assert.Equal("64", windows.Architecture);
        Assert.True(windows.HasPublicManifest);
        var older = info.WindowsDepots[1];
        Assert.Null(older.Name);
        Assert.Equal(2048UL, older.Size);
        Assert.Null(older.Architecture);
        Assert.True(older.HasPublicManifest);
        Assert.Empty(info.Problems);
    }

    [Fact]
    public void ReadsTheManifestIdInBothForms()
    {
        var depots = AppInfo()["depots"]!;

        Assert.Equal(WindowsManifest, AppInfoReader.ReadManifestId(depots["4100000111"]!["manifests"]!["public"]));
        Assert.Equal(OlderManifest, AppInfoReader.ReadManifestId(depots["4100000113"]!["manifests"]!["public"]));
        Assert.Null(AppInfoReader.ReadManifestId(null));
    }

    [Fact]
    public void ReportsMissingInformation()
    {
        var info = AppInfoReader.Read(AppId, null);

        Assert.Null(info.Name);
        Assert.Empty(info.WindowsDepots);
        Assert.Equal(["Steam returned no information for the app."], info.Problems);
    }

    [Fact]
    public void ReportsAMissingCommonSection()
    {
        var info = AppInfoReader.Read(AppId, Section("appinfo", AppInfo()["depots"]!));

        Assert.Null(info.Name);
        Assert.Contains("The app's information has no common section.", info.Problems);
        Assert.Equal(2, info.WindowsDepots.Count);
    }

    [Fact]
    public void ReportsAMissingDepotsSection()
    {
        var info = AppInfoReader.Read(AppId, Section("appinfo", Section("common", Value("name", "Lantern Test App"))));

        Assert.Equal("Lantern Test App", info.Name);
        Assert.Empty(info.WindowsDepots);
        Assert.Equal(["The app's information has no depots section."], info.Problems);
    }

    [Fact]
    public void ReportsADepotWithoutAManifestOrASize()
    {
        var info = AppInfoReader.Read(
            AppId,
            Section(
                "appinfo",
                Section("common", Value("name", "Lantern Test App")),
                Section("depots", Section("4100000111", Section("config", Value("oslist", "linux,windows"))))));

        var depot = Assert.Single(info.WindowsDepots);
        Assert.False(depot.HasPublicManifest);
        Assert.Null(depot.Size);
        Assert.Equal(["Depot 4100000111 names no public manifest.", "Depot 4100000111 gives no size."], info.Problems);
    }

    [Fact]
    public void ReportsAnAppWithoutAWindowsDepot()
    {
        var info = AppInfoReader.Read(
            AppId,
            Section(
                "appinfo",
                Section("common", Value("name", "Lantern Test App")),
                Section("depots", Section("4100000112", Section("config", Value("oslist", "macos"))))));

        Assert.Empty(info.WindowsDepots);
        Assert.Equal(["The app's information lists no Windows depot."], info.Problems);
    }

    [Fact]
    public void IgnoresValuesThatAreNoNumbers()
    {
        var info = AppInfoReader.Read(
            AppId,
            Section(
                "appinfo",
                Section("common", Value("name", " ")),
                Section(
                    "depots",
                    Section("4100000111", Value("maxsize", "-5"), Section("manifests", Section("public", Value("gid", "x")))))));

        Assert.Null(info.Name);
        var depot = Assert.Single(info.WindowsDepots);
        Assert.Null(depot.Size);
        Assert.False(depot.HasPublicManifest);
        Assert.Contains("The app's information names no app name.", info.Problems);
    }

    // One rule for Windows content, for the gate and for the library: a depot without a list takes
    // the app's own list.
    [Fact]
    public void ADepotWithoutAnOsListTakesTheAppsOwn()
    {
        var macApp = Section(
            "appinfo",
            Section("common", Value("name", "Lantern Test App"), Value("oslist", "macos")),
            Section("depots", Section("4100000111", Value("maxsize", "5")), Section("4100000112", Section("config", Value("oslist", "windows")))));

        var info = AppInfoReader.Read(AppId, macApp);

        Assert.Equal([4100000112u], info.WindowsDepots.Select(depot => depot.DepotId));
    }

    [Fact]
    public void ThePackageReaderTakesTheAppsAndDepotsAndSkipsWhatItCannotRead()
    {
        var package = Section(
            "4100002200",
            Section("appids", Value("0", "4100000200"), Value("1", "x"), Value("2", "99999999999"), Section("3", Value("a", "1"))),
            Value("depotids", "text"));

        var content = PackageReader.Read(4100002200, package);

        Assert.Equal([4100000200u], content.AppIds);
        Assert.Empty(content.DepotIds);
        Assert.Empty(PackageReader.Read(1, null).AppIds);
    }

    private const string Folder = "0123456789abcdef0123456789abcdef01234567/";

    [Fact]
    public void NamesTheLargerEnglishCover()
    {
        var info = WithCovers(
            Section("image", Value("english", "small.jpg")),
            Section("image2x", Value("french", "french_2x.jpg"), Value("english", Folder + "large_2x.jpg")));

        Assert.Equal(Folder + "large_2x.jpg", AppInfoReader.ReadLibraryApp(AppId, info)!.Cover);
    }

    [Fact]
    public void NamesTheChineseCoverForAChinesePlayer()
    {
        var info = WithCovers(
            Section("image2x", Value("english", "english_2x.jpg")),
            Section("image", Value("schinese", "chinese.jpg")));

        Assert.Equal("english_2x.jpg", AppInfoReader.ReadLibraryApp(AppId, info)!.Cover);
        using var chinese = EnglishTexts.Chinese();
        Assert.Equal("chinese.jpg", AppInfoReader.ReadLibraryApp(AppId, info)!.Cover);
    }

    [Fact]
    public void NamesTheCoverOfAnotherLanguageWhereThereIsNoOther()
    {
        var info = WithCovers(
            Section("image", Value("french", "small.jpg")),
            Section("image2x", Value("german", "large_2x.jpg")));

        Assert.Equal("large_2x.jpg", AppInfoReader.ReadLibraryApp(AppId, info)!.Cover);
    }

    [Fact]
    public void ANameThatIsRefusedIsPassedOver()
    {
        var info = WithCovers(
            Section("image2x", Value("english", "../cover.jpg")),
            Section("image", Value("english", "small.jpg")));

        Assert.Equal("small.jpg", AppInfoReader.ReadLibraryApp(AppId, info)!.Cover);
    }

    [Fact]
    public void WhereSomethingElseStandsThereIsNoCover()
    {
        KeyValueNode?[] assets =
        [
            null,
            Value("library_assets_full", "cover.jpg"),
            Section("library_assets_full", Value("library_capsule", "cover.jpg")),
            Section("library_assets_full", Section("library_capsule", Value("image", "cover.jpg"))),
            Section("library_assets_full", Section("library_capsule", Section("image", Section("english")))),
            Section("library_assets_full", Section("library_capsule", Section("image", Value("english", "cover.gif")))),
        ];

        Assert.All(assets, asset =>
        {
            KeyValueNode[] children = asset is null ? [Value("name", "Lantern")] : [Value("name", "Lantern"), asset];
            var info = Section("appinfo", Section("common", children));
            Assert.Null(AppInfoReader.ReadLibraryApp(AppId, info)!.Cover);
        });
    }

    private static KeyValueNode WithCovers(params KeyValueNode[] sizes) => Section(
        "appinfo",
        Section(
            "common",
            Value("name", "Lantern Test App"),
            Section("library_assets_full", Section("library_capsule", sizes))));
}
