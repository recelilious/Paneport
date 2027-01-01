// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Downloads;
using Xunit;
using static Paneport.Core.Tests.Files.FileWorkspace;

namespace Paneport.Core.Tests.Files;

// S8.5.9: files that come into the file manager from outside and files that it hands to other apps
// (docs/design/file-manager.md).
public sealed class FileImportShareTests
{
    private const FilePlaceKind Steam = FilePlaceKind.SteamTitle;
    private const FilePlaceKind Drive = FilePlaceKind.DriveC;
    private const FilePlaceKind Imported = FilePlaceKind.Imported;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<FileResult> ShareAsync(FileManager manager, FilePlaceKind kind, params string[] items)
    {
        var locations = new List<FileLocation>();
        foreach (var item in items)
        {
            locations.Add(await LocationAsync(manager, kind, item));
        }

        return await manager.RunAsync(await manager.PlanShareAsync(locations, Token), FileAnswer.None, null, Token);
    }

    [Fact]
    public async Task AnImportCopiesFilesAndFoldersFromOutside()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Outside, "one/save.dat", "one");
        Write(workspace.Outside, "two/save.dat", "two");
        Write(workspace.Outside, "pack/sub/a");
        var manager = workspace.Manager();

        var plan = await manager.PlanImportAsync(
            [At(workspace.Outside, "one/save.dat"), At(workspace.Outside, "two/save.dat"), At(workspace.Outside, "pack")],
            await LocationAsync(manager, Imported),
            Token);
        var result = await manager.RunAsync(plan, FileAnswer.None, null, Token);

        Assert.Null(result.Refusal);
        Assert.Equal(3, result.Files);
        Assert.Equal("one", File.ReadAllText(At(workspace.Imported, "save.dat")));
        Assert.Equal("two", File.ReadAllText(At(workspace.Imported, "save 2.dat")));
        Assert.True(File.Exists(At(workspace.Imported, "pack/sub/a")));
        Assert.True(File.Exists(At(workspace.Outside, "pack/sub/a")));
        Assert.Empty(workspace.StagingEntries());
    }

    [Theory]
    [InlineData("engine.dll", FileProblem.ReplacesSteamProgram)]
    [InlineData("mine.dll", null)]
    public async Task AnImportFollowsTheRulesOfItsTarget(string name, FileProblem? problem)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        Write(workspace.Outside, name, "mine");
        var manager = workspace.Manager();

        var plan = await manager.PlanImportAsync([At(workspace.Outside, name)], await LocationAsync(manager, Steam), Token);
        var result = await manager.RunAsync(plan, FileAnswer.Replace, null, Token);

        Assert.Equal(problem, result.Refusal?.Problem);
        Assert.Equal(problem is null ? "mine" : name, File.ReadAllText(At(workspace.Game, name)));
    }

    [Theory]
    [InlineData("game")]
    [InlineData("container")]
    [InlineData("valve")]
    public async Task WhatLiesInTheAppIsNotImported(string what)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        workspace.AddDrive();
        var path = what switch
        {
            "game" => At(workspace.Game, "data/pack.dat"),
            "container" => Path.GetDirectoryName(workspace.Container + Path.DirectorySeparatorChar + "x")!,
            _ => At(workspace.Drive, Secrets[0]),
        };
        var manager = workspace.Manager();

        var plan = await manager.PlanImportAsync([path], await LocationAsync(manager, Imported), Token);

        Assert.Equal(FileProblem.InsideApp, plan.Refusal?.Problem);
    }

    [Fact]
    public async Task ALinkFromOutsideIntoTheAppDoesNotPassAndLinksOfAFolderAreLeftOut()
    {
        using var workspace = new FileWorkspace();
        workspace.AddDrive();
        Write(workspace.Outside, "folder/a");
        if (!LinkSupport.TryCreateFolderLink(At(workspace.Outside, "folder/into"), workspace.Drive))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        var manager = workspace.Manager();
        var imported = await LocationAsync(manager, Imported);

        var through = await manager.PlanImportAsync([At(workspace.Outside, "folder/into/ProgramData")], imported, Token);
        Assert.Equal(FileProblem.InsideApp, through.Refusal?.Problem);

        var plan = await manager.PlanImportAsync([At(workspace.Outside, "folder")], imported, Token);
        Assert.Null((await manager.RunAsync(plan, FileAnswer.None, null, Token)).Refusal);

        Assert.Equal(["folder/"], Describe(workspace.Imported).Where(line => line.EndsWith('/')));
        Assert.Equal(2, Describe(workspace.Imported).Count);
    }

    [Fact]
    public async Task AFailedImportAndOneWhileAGameRunsLeaveNothing()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Outside, "a");
        var manager = workspace.Manager(new FailingOps([1]));
        var plan = await manager.PlanImportAsync([At(workspace.Outside, "a")], await LocationAsync(manager, Imported), Token);

        Assert.Equal(FileProblem.Failed, (await manager.RunAsync(plan, FileAnswer.None, null, Token)).Refusal?.Problem);
        workspace.GameRuns = true;
        Assert.Equal(FileProblem.GameRuns, (await manager.RunAsync(plan, FileAnswer.None, null, Token)).Refusal?.Problem);

        Assert.Empty(Describe(workspace.Imported));
        Assert.Empty(workspace.StagingEntries());
    }

    [Fact]
    public async Task AShareOfPlainEntriesGivesTheirOwnPaths()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a");
        Write(workspace.Imported, "folder/b");

        var result = await ShareAsync(workspace.Manager(), Imported, "a", "folder");

        Assert.Equal([At(workspace.Imported, "a"), At(workspace.Imported, "folder")], result.Paths);
        Assert.Empty(workspace.StagingEntries());
    }

    [Theory]
    [InlineData("orchard.exe")]
    [InlineData("data/pack.dat")]
    public async Task AFileThatSteamInstalledIsNotShared(string item)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();

        var result = await ShareAsync(workspace.Manager(), Steam, item);

        Assert.Equal(FileProblem.SteamNotShared, result.Refusal?.Problem);
        Assert.Empty(result.Paths);
    }

    [Fact]
    public async Task AFolderOfATitleIsSharedAsACopyWithoutWhatSteamInstalled()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        var manager = workspace.Manager();

        var result = await ShareAsync(manager, Steam, "data");

        var path = Assert.Single(result.Paths);
        Assert.StartsWith(workspace.Shares, path, StringComparison.Ordinal);
        Assert.Equal("data", Path.GetFileName(path));
        Assert.Equal(["save.sav"], Directory.EnumerateFileSystemEntries(path).Select(Path.GetFileName));

        // The copy stays through the next work, until the page gives it back.
        await manager.RunAsync(
            await manager.PlanNewFolderAsync(await LocationAsync(manager, Imported), null, Token), FileAnswer.None, null, Token);
        Assert.True(Directory.Exists(path));
        await manager.ReleaseShareAsync(result);
        Assert.False(Directory.Exists(path));
        Assert.True(File.Exists(At(workspace.Game, "data/pack.dat")));
    }

    // The deletions of what an earlier run of the app left go on after the start, while the player may share already.
    [Fact]
    public async Task TheStartDeletesTheCopiesOfAnEarlierRunAndNoneOfItsOwn()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        var earlier = Assert.Single((await ShareAsync(workspace.Manager(), Steam, "data")).Paths);
        Write(workspace.Runs, "00000001/new/0");
        using var goOn = new ManualResetEventSlim();
        using var manager = workspace.Manager(new FailingOps(beforeDelete: () => goOn.Wait(TimeSpan.FromSeconds(20))));

        var own = Assert.Single((await ShareAsync(manager, Steam, "data")).Paths);
        goOn.Set();
        await manager.Cleared;

        Assert.False(Directory.Exists(earlier));
        Assert.Equal(["save.sav"], Directory.EnumerateFileSystemEntries(own).Select(Path.GetFileName));
        Assert.Empty(Describe(workspace.Runs));
    }

    [Fact]
    public async Task CopiesThatCannotBeListedHoldNothingUp()
    {
        using var workspace = new FileWorkspace();
        Write(workspace.Imported, "a");
        Directory.CreateDirectory(workspace.Shares);
        using var shut = DiskOfTheTest.Shut(workspace.Shares);
        using var manager = workspace.Manager();

        await manager.RecoverAsync();

        Assert.Single((await manager.ListAsync(await LocationAsync(manager, Imported), Token)).Items);
    }

    [Fact]
    public async Task AFolderWithOnlyWhatSteamInstalledHasNothingToShare()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();

        var result = await ShareAsync(workspace.Manager(), Steam, "bin");

        Assert.Equal(FileProblem.NothingToShare, result.Refusal?.Problem);
    }

    // Nothing stands in the way of what the user added, and nobody is told of Valve's folders, which no page shows.
    [Theory]
    [InlineData(Steam, "data", 2)]
    [InlineData(Steam, "mods", 0)]
    [InlineData(Drive, "users", 0)]
    public async Task APlanSaysHowManyFilesAShareLeavesOut(FilePlaceKind kind, string item, int files)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        workspace.AddDrive();
        var manager = workspace.Manager();

        var plan = await manager.PlanShareAsync([await LocationAsync(manager, kind, item)], Token);

        Assert.Equal((null, files), (plan.Refusal, plan.StaysOut));
    }

    [Fact]
    public async Task AFolderAboveValvesIsSharedWithoutThem()
    {
        using var workspace = new FileWorkspace();
        workspace.AddDrive();

        var result = await ShareAsync(workspace.Manager(), Drive, "users");

        var lines = Describe(Assert.Single(result.Paths));
        Assert.Contains(lines, line => line.StartsWith("paneport/Documents/slot.sav ", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.Contains("Steam", StringComparison.Ordinal));
        Assert.Equal(2, result.Files);
    }

    [Fact]
    public async Task AShareWorksWhileAGameRunsAndTheTitleIsUpdatedButGivesNoSteamFile()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        Write(workspace.Imported, "a");
        workspace.GameRuns = true;
        workspace.Steam.Publish(FilePlacesTests.Downloading(InstallStatus.Downloading));
        var manager = workspace.Manager();

        Assert.Null((await ShareAsync(manager, Imported, "a")).Refusal);
        var shared = await ShareAsync(manager, Steam, "data");
        Assert.Equal(["save.sav"], Directory.GetFiles(Assert.Single(shared.Paths)).Select(Path.GetFileName));
        Assert.Equal(FileProblem.SteamNotShared, (await ShareAsync(manager, Steam, "data/pack.dat")).Refusal?.Problem);
    }

    [Theory]
    [InlineData("data/save.sav", null)]
    [InlineData("mods", null)]
    [InlineData("data", FileProblem.NoSpace)]
    public async Task OnlyAShareThatCopiesNeedsFreeSpace(string item, FileProblem? problem)
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        workspace.FreeBytes = 1;

        Assert.Equal(problem, (await ShareAsync(workspace.Manager(), Steam, item)).Refusal?.Problem);
    }

    [Fact]
    public async Task WhatAShareLeftGoesAtTheNextStart()
    {
        using var workspace = new FileWorkspace();
        workspace.AddSteamTitle();
        Assert.Null((await ShareAsync(workspace.Manager(), Steam, "data")).Refusal);
        Assert.NotEmpty(Describe(workspace.Shares));

        var next = workspace.Manager();
        await next.RecoverAsync();
        await next.Cleared;

        Assert.Empty(Describe(workspace.Shares));
    }

    [Theory]
    [InlineData("far.sav", ".far.sav.icloud")]
    [InlineData("folder", "folder/.far.sav.icloud")]
    public async Task WhatIsOnlyInTheCloudDoesNotComeInAsAStandIn(string picked, string standIn)
    {
        using var workspace = new FileWorkspace();
        Directory.CreateDirectory(workspace.Drive);
        Write(workspace.Outside, standIn);
        var manager = workspace.Manager();

        var plan = await manager.PlanImportAsync([At(workspace.Outside, picked)], await LocationAsync(manager, Drive), Token);

        Assert.Equal(FileProblem.NotDownloaded, plan.Refusal?.Problem);
    }
}
