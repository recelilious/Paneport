// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Dock;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Downloads;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// S8.0.1: the session's library folder and its drive (docs/design/dock-host.md section 4.2), on a real
// disk. On Windows, where no file name holds a colon, the drive's link has another name and the links are
// junctions; elsewhere every test runs what ships.
public sealed class DockLibraryDriveTests : IDisposable
{
    private const uint AppId = 480;
    private const string GameName = "Copper Orchard";
    private const string NoLinks = "This system does not let the test create links.";

    private static readonly string s_linkName = OperatingSystem.IsWindows() ? "l-drive" : DockLibraryDrive.LinkName;

    private readonly TemporaryFolder _root = new();
    private readonly RecordingLog _log = new();
    private readonly LibraryFolders _library;
    private readonly string _prefix;
    private readonly string _folder;
    private readonly DockLibraryDrive _drive;

    public DockLibraryDriveTests()
    {
        _library = new LibraryFolders(
            StorageLayout.PathOf(_root.Path, StorageLayout.Library), StorageLayout.PathOf(_root.Path, StorageLayout.Downloads));
        _prefix = Path.Combine(StorageLayout.PathOf(_root.Path, StorageLayout.Prefixes), "shared");
        _folder = Path.Combine(StorageLayout.PathOf(_root.Path, StorageLayout.Runtime), "steam-library");
        Directory.CreateDirectory(_prefix);
        Directory.CreateDirectory(_library.Common);
        _drive = DriveOf(_root.Path);
    }

    private string Link => Path.Combine(_prefix, "dosdevices", s_linkName);

    private string Game => _library.InstallFolderOf(GameName);

    private string GameFile => Path.Combine(Game, "game.exe");

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task TheDriveShowsTheOneTitleOfTheSession()
    {
        RequireLinks();
        await InstallAsync(AppId, GameName);
        await InstallAsync(481, "Other Game");

        _drive.Create(_prefix, Install());

        // Everything through the drive, as Valve's client sees it.
        var apps = Path.Combine(Link, "steamapps");
        Assert.Equal(["appmanifest_480.acf"], Directory.GetFiles(apps).Select(Path.GetFileName));
        Assert.Equal([GameName], Directory.GetDirectories(Path.Combine(apps, "common")).Select(Path.GetFileName));
        Assert.True(File.Exists(Path.Combine(apps, "common", GameName, "game.exe")));
        Assert.Equal(
            await File.ReadAllTextAsync(_library.AppManifestOf(AppId), TestContext.Current.CancellationToken),
            await File.ReadAllTextAsync(Path.Combine(apps, "appmanifest_480.acf"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TheFolderIsMadeAnewForEachSession()
    {
        RequireLinks();
        await InstallAsync(AppId, GameName);
        await InstallAsync(481, "Other Game");
        _drive.Create(_prefix, new SteamInstall(481, _library.InstallFolderOf("Other Game"), "content"));
        await File.WriteAllTextAsync(Path.Combine(_folder, "left.txt"), "left", TestContext.Current.CancellationToken);

        _drive.Create(_prefix, Install());

        Assert.False(File.Exists(Path.Combine(_folder, "left.txt")));
        Assert.Equal(["appmanifest_480.acf"], Directory.GetFiles(Path.Combine(Link, "steamapps")).Select(Path.GetFileName));
        Assert.True(File.Exists(Path.Combine(_library.InstallFolderOf("Other Game"), "game.exe")));
    }

    [Fact]
    public async Task ARemovalTakesTheLinksAndNeverTheGame()
    {
        RequireLinks();
        await InstallAsync(AppId, GameName);
        _drive.Create(_prefix, Install());

        Assert.True(_drive.Remove(_prefix));

        Assert.False(Path.Exists(Link));
        Assert.False(Directory.Exists(_folder));
        Assert.True(Directory.Exists(Path.Combine(_prefix, "dosdevices")));
        Assert.True(File.Exists(GameFile));
        Assert.True(File.Exists(_library.AppManifestOf(AppId)));

        // Nothing is left to do the second time.
        Assert.True(_drive.Remove(_prefix));
    }

    // A killed app leaves the folder deleted or not, and the link either way.
    [Fact]
    public async Task ALinkWhoseTargetIsGoneIsRemovedToo()
    {
        RequireLinks();
        await InstallAsync(AppId, GameName);
        _drive.Create(_prefix, Install());
        Directory.Move(_folder, _folder + "-elsewhere");

        Assert.True(_drive.Remove(_prefix));

        Assert.Null(new DirectoryInfo(Link).LinkTarget);
        Assert.DoesNotContain(s_linkName, Directory.EnumerateFileSystemEntries(Path.Combine(_prefix, "dosdevices")).Select(Path.GetFileName));
    }

    [Fact]
    public async Task TheAppsLaunchClearsEveryPrefixAndTheFolder()
    {
        RequireLinks();
        await InstallAsync(AppId, GameName);
        _drive.Create(_prefix, Install());
        var other = Path.Combine(Path.GetDirectoryName(_prefix)!, "app-480");
        Directory.CreateDirectory(Path.Combine(other, "dosdevices"));
        MakeLink(Path.Combine(other, "dosdevices", s_linkName), Game);

        _drive.RemoveAll();

        Assert.False(Path.Exists(Link));
        Assert.False(Path.Exists(Path.Combine(other, "dosdevices", s_linkName)));
        Assert.False(Directory.Exists(_folder));
        Assert.True(File.Exists(GameFile));
        Assert.Empty(_log.Lines);
    }

    [Fact]
    public void TheAppsLaunchWithNothingInTheContainerDoesNothing()
    {
        using var empty = new TemporaryFolder();
        DriveOf(empty.Path).RemoveAll();

        Assert.Empty(Directory.EnumerateFileSystemEntries(empty.Path));
        Assert.Empty(_log.Lines);
    }

    [Fact]
    public void APrefixWithoutDrivesHasNoneToRemove()
    {
        Assert.True(_drive.Remove(_prefix));
        Assert.False(Directory.Exists(Path.Combine(_prefix, "dosdevices")));
    }

    // A file is not what the app made, but it stands where the drive goes and holds nobody's data.
    [Fact]
    public void AFileUnderTheDrivesNameIsRemoved()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Link)!);
        File.WriteAllText(Link, "file");

        Assert.True(_drive.Remove(_prefix));
        Assert.False(File.Exists(Link));
    }

    [Fact]
    public void AFolderUnderTheDrivesNameStaysAndCountsAsADrive()
    {
        Directory.CreateDirectory(Link);
        File.WriteAllText(Path.Combine(Link, "kept.txt"), "kept");

        Assert.False(_drive.Remove(_prefix));

        Assert.True(File.Exists(Path.Combine(Link, "kept.txt")));
        NoPathInTheLog();
    }

    [Fact]
    public void ADrivesFolderThatIsALinkIsNeitherEnteredNorChanged()
    {
        RequireLinks();
        var outside = _root.FileOf("outside");
        Directory.CreateDirectory(outside);
        MakeLink(Path.Combine(outside, s_linkName), Game);
        MakeLink(Path.Combine(_prefix, "dosdevices"), outside);

        Assert.False(_drive.Remove(_prefix));

        Assert.NotNull(new DirectoryInfo(Path.Combine(outside, s_linkName)).LinkTarget);
        NoPathInTheLog();
    }

    [Fact]
    public async Task APrefixThatIsALinkGetsNoDrive()
    {
        RequireLinks();
        await InstallAsync(AppId, GameName);
        var outside = _root.FileOf("outside");
        Directory.CreateDirectory(outside);
        var linked = Path.Combine(Path.GetDirectoryName(_prefix)!, "linked");
        MakeLink(linked, outside);

        Assert.Throws<IOException>(() => _drive.Create(linked, Install()));

        Assert.Empty(Directory.EnumerateFileSystemEntries(outside));
    }

    [Fact]
    public async Task AFolderThatIsNoPrefixGetsNoDrive()
    {
        await InstallAsync(AppId, GameName);
        var elsewhere = _root.FileOf("elsewhere");
        Directory.CreateDirectory(elsewhere);

        Assert.False(_drive.Remove(elsewhere));
        Assert.Throws<IOException>(() => _drive.Create(elsewhere, Install()));
        Assert.Throws<IOException>(() => _drive.Create(Path.Combine(_prefix, "..", "missing"), Install()));

        Assert.Empty(Directory.EnumerateFileSystemEntries(elsewhere));
    }

    [Theory]
    [InlineData(true, AppId, GameName)]
    [InlineData(false, 481u, GameName)]
    [InlineData(false, AppId, "Another Folder")]
    public async Task AManifestThatDoesNotDescribeAWholeInstallMakesNoDrive(bool updateNeeded, uint appId, string installDir)
    {
        await InstallAsync(AppId, GameName);
        File.Delete(_library.AppManifestOf(AppId));
        await SaveManifestAsync(appId, installDir, updateNeeded);
        if (appId != AppId)
        {
            File.Move(_library.AppManifestOf(appId), _library.AppManifestOf(AppId));
        }

        Assert.Throws<IOException>(() => _drive.Create(_prefix, Install()));

        Assert.False(Path.Exists(Link));
        Assert.False(Directory.Exists(_folder));
    }

    [Fact]
    public async Task AMissingManifestOrInstallFolderMakesNoDrive()
    {
        await InstallAsync(AppId, GameName);
        File.Delete(_library.AppManifestOf(AppId));
        Assert.ThrowsAny<IOException>(() => _drive.Create(_prefix, Install()));

        await SaveManifestAsync(AppId, GameName, updateNeeded: false);
        Directory.Delete(Game, recursive: true);
        Assert.Throws<IOException>(() => _drive.Create(_prefix, Install()));

        Assert.False(Path.Exists(Link));
    }

    [Fact]
    public async Task AnInstallOutsideTheLibraryMakesNoDrive()
    {
        await InstallAsync(AppId, GameName);
        var outside = _root.FileOf(GameName);
        Directory.CreateDirectory(outside);

        Assert.Throws<IOException>(() => _drive.Create(_prefix, new SteamInstall(AppId, outside, "content")));
        Assert.False(Path.Exists(Link));
    }

    // The name that the session's start publishes as the drive L:.
    [Fact]
    public void TheShippedLinkIsTheDriveL() => Assert.Equal("l:", DockLibraryDrive.LinkName);

    private DockLibraryDrive DriveOf(string root) => OperatingSystem.IsWindows()
        ? new DockLibraryDrive(root, _log, s_linkName, MakeLink)
        : new DockLibraryDrive(root, _log);

    private static void MakeLink(string link, string target)
    {
        if (!LinkSupport.TryCreateFolderLink(link, target))
        {
            throw new IOException(NoLinks);
        }
    }

    private void RequireLinks()
    {
        var probe = _root.FileOf("probe");
        Assert.SkipUnless(LinkSupport.TryCreateFolderLink(probe, _root.Path), NoLinks);
        Directory.Delete(probe);
    }

    private SteamInstall Install() => new(AppId, Game, "content");

    private async Task InstallAsync(uint appId, string installDir)
    {
        var folder = _library.InstallFolderOf(installDir);
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, "game.exe"), [0x4D, 0x5A], TestContext.Current.CancellationToken);
        await SaveManifestAsync(appId, installDir, updateNeeded: false);
    }

    private Task SaveManifestAsync(uint appId, string installDir, bool updateNeeded) =>
        new InstalledTitles(_library, new PhysicalFileSystem(), _log).SaveAsync(
            new AppManifest(appId, installDir, installDir, 1000, "english", updateNeeded, DateTimeOffset.UnixEpoch, 1024, []),
            TestContext.Current.CancellationToken);

    private void NoPathInTheLog()
    {
        Assert.NotEmpty(_log.Lines);
        Assert.All(_log.Lines, line => Assert.DoesNotContain(_root.Path, line.Message, StringComparison.OrdinalIgnoreCase));
        Assert.All(_log.Lines, line => Assert.DoesNotContain("shared", line.Message, StringComparison.OrdinalIgnoreCase));
    }
}
