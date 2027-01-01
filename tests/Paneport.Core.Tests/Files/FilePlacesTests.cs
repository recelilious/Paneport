// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Downloads;
using Xunit;
using static Paneport.Core.Tests.Files.FileWorkspace;

namespace Paneport.Core.Tests.Files;

// S8.5.9: the places of the file manager, its entries and what is allowed with them
// (docs/design/file-manager.md).
public sealed class FilePlacesTests
{
    private const FileActions Everything = FileActions.Copy | FileActions.Rename | FileActions.Move
        | FileActions.Delete | FileActions.Replace | FileActions.Share;

    private const FileActions Changes = FileActions.Rename | FileActions.Move | FileActions.Delete | FileActions.Replace;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ThePlacesAreTheTitlesByNameThenEachDriveThenImportedAndExported()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        workspace.AddAddedTitle("zebra", "Zebra");
        workspace.AddAddedTitle("abacus", "abacus");
        workspace.AddDrive("local-zebra");
        workspace.AddDrive();
        Directory.CreateDirectory(Path.Combine(workspace.PathOf(StorageLayout.Prefixes), "empty"));

        var places = await workspace.Manager().PlacesAsync(Token);

        Assert.Equal(
            ["abacus", "Orchard", "Zebra", "Drive C", "Drive C of Zebra", "Imported", "Exported"],
            places.Select(place => place.Name));
    }

    // S8.5.23: what the app itself holds is not the player's to change.
    [Fact]
    public async Task ATitleWhoseFilesAreInTheAppIsNoPlace()
    {
        using var workspace = new FileWorkspace();
        workspace.AddAddedTitle();
        workspace.AddGameCheck();

        var places = await workspace.Manager().PlacesAsync(Token);

        Assert.Equal(["Lantern", "Imported", "Exported"], places.Select(place => place.Name));
    }

    [Fact]
    public async Task APlaceWhoseFolderIsNotThereIsLeftOut()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        Directory.Delete(workspace.Game, recursive: true);
        Directory.Delete(workspace.Exported);

        var places = await workspace.Manager().PlacesAsync(Token);

        Assert.Equal([FilePlaceKind.Imported], places.Select(place => place.Kind));
    }

    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("../Saves")]
    [InlineData("a/../..")]
    [InlineData("/a")]
    [InlineData("\\a")]
    [InlineData("a\\..\\..")]
    [InlineData("C:")]
    [InlineData("C:\\a")]
    [InlineData("a//b")]
    [InlineData("a/")]
    [InlineData("a.")]
    [InlineData("a ")]
    [InlineData("a?b")]
    [InlineData("a:stream")]
    [InlineData("NUL")]
    public async Task APathThatCouldLeaveItsPlaceFindsNothing(string path)
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a/b");
        var manager = workspace.Manager();
        var location = await LocationAsync(manager, FilePlaceKind.Imported, path);

        var failure = await Assert.ThrowsAsync<IOException>(() => manager.ListAsync(location, Token));

        Assert.Equal(FileTexts.Refusal(FileProblem.NotThere), failure.Message);
    }

    [Fact]
    public async Task APathInAnotherCaseThanOnTheDiskFindsNothing()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "Folder/a.txt");
        var manager = workspace.Manager();
        var location = await LocationAsync(manager, FilePlaceKind.Imported, "folder");

        await Assert.ThrowsAsync<IOException>(() => manager.ListAsync(location, Token));
    }

    [Fact]
    public async Task ALinkIsNotListedNotFollowedAndNoPlace()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Outside, "secret.txt");
        Write(workspace.Imported, "plain/a.txt");
        if (!LinkSupport.TryCreateFolderLink(Path.Combine(workspace.Imported, "way-out"), workspace.Outside))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        Directory.Delete(workspace.Exported);
        Assert.True(LinkSupport.TryCreateFolderLink(workspace.Exported, workspace.Outside));
        var manager = workspace.Manager();
        var root = await LocationAsync(manager, FilePlaceKind.Imported);

        var listing = await manager.ListAsync(root, Token);

        Assert.Equal(["plain"], listing.Items.Select(item => item.Name));
        await Assert.ThrowsAsync<IOException>(() => manager.ListAsync(root.Child("way-out"), Token));
        Assert.DoesNotContain(await manager.PlacesAsync(Token), place => place.Kind == FilePlaceKind.Exported);
    }

    [Fact]
    public async Task ANameThatEndsInAQuestionMarkIsWinesLinkOnlyWhereWineWrites()
    {
        using var workspace = new FileWorkspace();
        workspace.AddDrive();
        if (OperatingSystem.IsWindows())
        {
            // Windows allows no name with a question mark, so there is nothing to list here.
            Assert.ThrowsAny<IOException>(() => Write(workspace.Imported, "why?"));
            return;
        }

        Write(workspace.Drive, "folder/link?");
        Write(workspace.Imported, "why?");
        var manager = workspace.Manager();

        var drive = await manager.ListAsync(await LocationAsync(manager, FilePlaceKind.DriveC, "folder"), Token);
        var imported = await manager.ListAsync(await LocationAsync(manager, FilePlaceKind.Imported), Token);

        Assert.Empty(drive.Items);
        Assert.Equal(("why?", FileActions.None), (Assert.Single(imported.Items).Name, imported.Items[0].Allowed));
    }

    [Theory]
    [InlineData("orchard.exe")]
    [InlineData("engine.dll")]
    [InlineData("filter.sys")]
    [InlineData("bin/x64/core.dll")]
    public async Task AProgramFileThatSteamInstalledCanBeCopiedAndNothingElse(string path)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();

        var item = await ItemAsync(workspace.Manager(), FilePlaceKind.SteamTitle, path);

        Assert.Equal((FileActions.Copy, FileOwner.Steam, true), (item.Allowed, item.Owner, item.StaysInApp));
    }

    [Theory]
    [InlineData("data/pack.dat")]
    [InlineData("data/notes.txt")]
    public async Task AnotherFileThatSteamInstalledIsNotSharedAndStaysInTheApp(string path)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();

        var item = await ItemAsync(workspace.Manager(), FilePlaceKind.SteamTitle, path);

        Assert.Equal((Everything & ~FileActions.Share, FileOwner.Steam, true), (item.Allowed, item.Owner, item.StaysInApp));
    }

    [Theory]
    [InlineData("data/save.sav")]
    [InlineData("mods/extra.dll")]
    [InlineData("mods")]
    public async Task WhatTheManifestDoesNotNameIsTheUsers(string path)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();

        var item = await ItemAsync(workspace.Manager(), FilePlaceKind.SteamTitle, path);

        Assert.Equal((Everything, FileOwner.User, false), (item.Allowed, item.Owner, item.StaysInApp));
    }

    [Theory]
    [InlineData("bin")]
    [InlineData("bin/x64")]
    public async Task AFolderThatHoldsAProgramFileOfSteamStaysAsAWhole(string path)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();

        var item = await ItemAsync(workspace.Manager(), FilePlaceKind.SteamTitle, path);

        Assert.Equal(FileActions.Copy | FileActions.Share, item.Allowed);
        Assert.Equal((FileOwner.Steam, true), (item.Owner, item.StaysInApp));
    }

    [Fact]
    public async Task AFolderWithOtherFilesOfSteamCanBeChangedAndSaysSteam()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();

        var item = await ItemAsync(workspace.Manager(), FilePlaceKind.SteamTitle, "data");

        Assert.Equal((Everything, FileOwner.Steam, true, 3L), (item.Allowed, item.Owner, item.StaysInApp, item.Size));
    }

    [Fact]
    public async Task WithoutTheManifestsOfATitleEveryProgramFileCountsAsSteams()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle(withDepotManifest: false);
        var manager = workspace.Manager();

        var library = await ItemAsync(manager, FilePlaceKind.SteamTitle, "mods/extra.dll");
        var folder = await ItemAsync(manager, FilePlaceKind.SteamTitle, "mods");
        var save = await ItemAsync(manager, FilePlaceKind.SteamTitle, "data/save.sav");

        Assert.Equal(FileActions.Copy, library.Allowed);
        Assert.Equal(FileActions.Copy | FileActions.Share, folder.Allowed);
        Assert.False(save.Allowed.HasFlag(FileActions.Share));
        Assert.True(save.StaysInApp);
    }

    // An update can wait for weeks. What it brings may already be in the folder, and the rest is the player's.
    [Fact]
    public async Task AnUnfinishedUpdateLeavesThePlayersFilesToThePlayer()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        workspace.AddUpdate("orchard.exe", "mods/extra.dll");
        var manager = workspace.Manager();

        var save = await ItemAsync(manager, FilePlaceKind.SteamTitle, "data/save.sav");
        var old = await ItemAsync(manager, FilePlaceKind.SteamTitle, "data/pack.dat");
        var brought = await ItemAsync(manager, FilePlaceKind.SteamTitle, "mods/extra.dll");

        Assert.Equal((FileActions.Copy | FileActions.Share, FileOwner.User, false), (save.Allowed, save.Owner, save.StaysInApp));
        Assert.Equal((FileActions.Copy, FileOwner.Steam, true), (old.Allowed, old.Owner, old.StaysInApp));
        Assert.Equal((FileActions.Copy, FileOwner.Steam, true), (brought.Allowed, brought.Owner, brought.StaysInApp));
    }

    [Theory]
    [InlineData("download.json", true)]
    [InlineData("*.manifest", true)]
    [InlineData(null, false)]
    public async Task OfAnUpdateThatCannotBeReadNothingIsKnown(string? damaged, bool unknown)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        workspace.AddUpdate(damaged is null ? null : ["orchard.exe"]);
        if (damaged is not null)
        {
            File.WriteAllText(Assert.Single(Directory.GetFiles(workspace.Folders.DownloadOf(App), damaged)), "damaged");
        }

        var save = await ItemAsync(workspace.Manager(), FilePlaceKind.SteamTitle, "data/save.sav");

        Assert.Equal(unknown, save.StaysInApp);
    }

    [Fact]
    public async Task ADamagedManifestCountsAsMissing()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        var manifest = Assert.Single(Directory.GetFiles(workspace.Folders.InstalledManifestsOf(App)));
        File.WriteAllText(manifest, "damaged");

        var item = await ItemAsync(workspace.Manager(), FilePlaceKind.SteamTitle, "mods/extra.dll");

        Assert.Equal(FileActions.Copy, item.Allowed);
    }

    [Fact]
    public async Task AFileInAnotherCaseThanTheManifestNamesItIsStillSteams()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        File.Delete(Path.Combine(workspace.Game, "orchard.exe"));
        Write(workspace.Game, "ORCHARD.Exe");

        var item = await ItemAsync(workspace.Manager(), FilePlaceKind.SteamTitle, "ORCHARD.Exe");

        Assert.Equal(FileActions.Copy, item.Allowed);
    }

    [Fact]
    public async Task ValvesFoldersAreNotListedNotCountedAndNotFound()
    {
        using var workspace = new FileWorkspace();
        workspace.AddDrive();
        var manager = workspace.Manager();
        var drive = await LocationAsync(manager, FilePlaceKind.DriveC);

        async Task<IEnumerable<string>> names(string path) =>
            (await manager.ListAsync(drive with { Path = path }, Token)).Items.Select(item => item.Name);

        Assert.Equal(["Other"], await names("Program Files (x86)"));
        Assert.Equal(["shared.txt"], await names("ProgramData"));
        Assert.Equal(["Orchard"], await names("users/paneport/AppData/Local"));
        Assert.Empty(await names("users/paneport/AppData/LocalLow"));
        Assert.Empty(await names("users/other/AppData/Roaming"));
        Assert.Equal(1, (await ItemAsync(manager, FilePlaceKind.DriveC, "Program Files (x86)")).Size);
        Assert.Equal(0, (await ItemAsync(manager, FilePlaceKind.DriveC, "users/paneport/AppData/LocalLow")).Size);
        foreach (var secret in Secrets)
        {
            var folder = secret[..secret.LastIndexOf('/')];
            await Assert.ThrowsAsync<IOException>(() => manager.ListAsync(drive with { Path = folder }, Token));
        }
    }

    [Theory]
    [InlineData("windows")]
    [InlineData("users")]
    [InlineData("users/paneport")]
    [InlineData("users/other")]
    [InlineData("users/paneport/AppData")]
    [InlineData("users/paneport/AppData/Local")]
    [InlineData("Program Files")]
    [InlineData("Program Files (x86)")]
    [InlineData("ProgramData")]
    public async Task AFolderThatWindowsNeedsOrThatHoldsValvesStaysAsAWhole(string path)
    {
        using var workspace = new FileWorkspace();
        workspace.AddDrive();

        var item = await ItemAsync(workspace.Manager(), FilePlaceKind.DriveC, path);

        Assert.Equal(FileActions.Copy | FileActions.Share | FileActions.Replace, item.Allowed);
    }

    [Theory]
    [InlineData("windows/system32/kernel.dll", FileOwner.Windows)]
    [InlineData("windows/system32", FileOwner.Windows)]
    [InlineData("Program Files/Tool", FileOwner.User)]
    [InlineData("users/paneport/Documents/slot.sav", FileOwner.User)]
    public async Task EverythingElseOfADriveCanBeChanged(string path, FileOwner owner)
    {
        using var workspace = new FileWorkspace();
        workspace.AddDrive();

        var item = await ItemAsync(workspace.Manager(), FilePlaceKind.DriveC, path);

        Assert.Equal((Everything, owner), (item.Allowed, item.Owner));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhileAGameRunsOrATitleIsAtWorkTheListSaysWhyNothingChanges(bool game)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        Write(workspace.Imported, "a.txt");
        workspace.GameRuns = game;
        if (!game)
        {
            workspace.Steam.Publish(Downloading(InstallStatus.Downloading));
        }

        var manager = workspace.Manager();

        var title = await manager.ListAsync(await LocationAsync(manager, FilePlaceKind.SteamTitle), Token);
        var imported = await manager.ListAsync(await LocationAsync(manager, FilePlaceKind.Imported), Token);

        Assert.Equal(game ? FileProblem.GameRuns : FileProblem.TitleBusy, title.Unchangeable?.Problem);
        Assert.Equal(game ? null : App, title.Unchangeable?.AppId);
        Assert.All(title.Items, item => Assert.Equal(FileActions.None, item.Allowed & Changes));
        Assert.All(title.Items, item => Assert.True(item.Allowed.HasFlag(FileActions.Copy)));
        Assert.Equal(game ? FileProblem.GameRuns : null, imported.Unchangeable?.Problem);
    }

    // The removal takes an unfinished download of the title along.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ATitleWithTheMarkOfARemovalIsAtWork(bool downloads)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        var mark = workspace.Folders.RemovalMarkOf(App);
        Directory.CreateDirectory(Path.GetDirectoryName(mark)!);
        File.WriteAllText(mark, SteamFolder);
        if (downloads)
        {
            workspace.Steam.Publish(Downloading(InstallStatus.Paused));
        }

        var manager = workspace.Manager();

        var listing = await manager.ListAsync(await LocationAsync(manager, FilePlaceKind.SteamTitle), Token);

        // Its page has nothing that would end it.
        Assert.Equal((FileProblem.TitleBusy, null), (listing.Unchangeable?.Problem, listing.Unchangeable?.AppId));
    }

    [Fact]
    public async Task ATitleWithADownloadOnTheDiskIsAtWorkBeforeTheLibraryHasReadIt()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        Write(workspace.Folders.DownloadOf(App), "download.json");
        var manager = workspace.Manager();

        var listing = await manager.ListAsync(await LocationAsync(manager, FilePlaceKind.SteamTitle), Token);

        Assert.Equal((FileProblem.TitleBusy, App), (listing.Unchangeable?.Problem, listing.Unchangeable?.AppId));
    }

    [Fact]
    public async Task AnAddedTitleThatIsBeingRemovedIsAtWork()
    {
        using var workspace = new FileWorkspace();
        workspace.AddAddedTitle();
        workspace.AddAddedTitle("kite", "Kite");
        workspace.BeingRemoved = TitleId.Local("lantern");
        var manager = workspace.Manager();
        var places = await manager.PlacesAsync(Token);

        async Task<FileProblem?> why(string name) => (await manager.ListAsync(
            new FileLocation(places.Single(place => place.Name == name), string.Empty), Token)).Unchangeable?.Problem;

        Assert.Equal(FileProblem.TitleBusy, await why("Lantern"));
        Assert.Null(await why("Kite"));
    }

    [Fact]
    public async Task TheDriveOfATitleWhoseWindowsFilesAreBeingDeletedIsAtWork()
    {
        using var workspace = new FileWorkspace();
        workspace.AddDrive();
        workspace.AddDrive("local-lantern");
        workspace.AddDrive("steam-480");
        var manager = workspace.Manager();
        var places = await manager.PlacesAsync(Token);

        async Task<FileProblem?> why(string place) => (await manager.ListAsync(
            new FileLocation(places.Single(one => one.Id == place), string.Empty), Token)).Unchangeable?.Problem;

        workspace.DriveBeingDeleted = TitleId.Local("lantern");
        Assert.Equal(FileProblem.TitleBusy, await why("drive/local-lantern"));
        Assert.Null(await why("drive/steam-480"));
        Assert.Null(await why("drive/shared"));

        workspace.DriveBeingDeleted = TitleId.Steam(480);
        Assert.Equal(FileProblem.TitleBusy, await why("drive/steam-480"));
        Assert.Null(await why("drive/local-lantern"));
    }

    [Fact]
    public async Task AFolderThatCannotBeReadHidesNoneOfTheOthers()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "open/a");
        Write(workspace.Imported, "shut/a");
        using var shut = DiskOfTheTest.Shut(At(workspace.Imported, "shut"));
        var manager = workspace.Manager();

        var listing = await manager.ListAsync(await LocationAsync(manager, FilePlaceKind.Imported), Token);

        Assert.Equal(["open", "shut"], listing.Items.Select(item => item.Name));
        Assert.Equal([false, true], listing.Items.Select(item => item.IsUnreadable));
        Assert.Equal(FileActions.None, listing.Items[1].Allowed);
    }

    [Theory]
    [InlineData(GameLaunchPhase.Idle, null, false)]
    [InlineData(GameLaunchPhase.Checking, SessionUser.Game, true)]
    [InlineData(GameLaunchPhase.Ended, SessionUser.Game, false)]
    [InlineData(GameLaunchPhase.Idle, SessionUser.Console, true)]
    [InlineData(GameLaunchPhase.Idle, SessionUser.FirstTry, true)]
    public void AnotherUserOfTheOneSessionCountsAsAGame(GameLaunchPhase phase, SessionUser? holder, bool session) =>
        Assert.Equal(session, FileManager.IsSession(phase, holder));

    [Theory]
    [InlineData(GameLaunchPhase.Idle, false)]
    [InlineData(GameLaunchPhase.Refused, false)]
    [InlineData(GameLaunchPhase.Checking, true)]
    [InlineData(GameLaunchPhase.Preparing, true)]
    [InlineData(GameLaunchPhase.Starting, true)]
    [InlineData(GameLaunchPhase.Running, true)]
    [InlineData(GameLaunchPhase.Stopping, true)]
    [InlineData(GameLaunchPhase.Ended, false)]
    public void ASessionStartsOrRunsInThesePhases(GameLaunchPhase phase, bool session) =>
        Assert.Equal(session, FileManager.IsSessionPhase(phase));

    [Fact]
    public async Task FoldersComeFirstAndTheKindIsTheExtensions()
    {
        using var workspace = new FileWorkspace();
        foreach (var name in new[] { "b.ZIP", "a.exe", "c.png", "d.ini", "e.bin", "z/a" })
        {
            Write(workspace.Imported, name);
        }

        var manager = workspace.Manager();

        var listing = await manager.ListAsync(await LocationAsync(manager, FilePlaceKind.Imported), Token);

        Assert.Equal(
            [
                ("z", FileItemKind.Folder), ("a.exe", FileItemKind.Program), ("b.ZIP", FileItemKind.Archive),
                ("c.png", FileItemKind.Picture), ("d.ini", FileItemKind.Text), ("e.bin", FileItemKind.Other),
            ],
            listing.Items.Select(item => (item.Name, item.Kind)));
    }

    internal static SteamLibraryState Downloading(InstallStatus status) =>
        new([], [new SteamDownload(App, "Orchard", status)]);
}
