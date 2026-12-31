// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Storage;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

// The button and the row from which the player chooses the program of a Steam game
// (start-without-steam.md section 6).
public sealed partial class SteamTitlePageTests
{
    [Fact]
    public async Task AGameWithoutAKnownProgramAsksForOneAndStartsNothing()
    {
        await NoProgramAsync("a.exe", "tools/b.exe");

        var page = await OpenAsync();

        Assert.Equal(
            (TitleAction.ChooseProgram, true, "Choose a program", TitlePageTexts.ProgramNotKnown),
            (page.Action, page.CanAct, page.ActionText, page.Line));
        Assert.Equal(
            (true, "How it starts", true, false, TitlePageTexts.NotChosenYet, true),
            (page.HasSection, page.SectionHeader, page.OffersPrograms, page.OffersSwitch, page.Program.Value,
                page.Program.CanChange));
        Assert.Equal(
            [("a.exe", false, "Probably this one"), ("b.exe", false, "tools")],
            Entries(page).Select(entry => (entry.Text, entry.IsChecked, entry.Detail)));

        // The button opens the menu of the row, and a tap on it does nothing else.
        Assert.Same(page.Program.Menu, page.ActionMenu);
        await page.ActCommand.ExecuteAsync(null);
        Assert.Equal((null, GameLaunchPhase.Idle), (page.Question, _games.Controller.Phase));
    }

    // The last program is named after the game, which helps only where there is another.
    [Theory]
    [InlineData("setup.exe|bin/x.exe|bin/lantern.exe", "bin · Probably this one")]
    [InlineData("lantern.exe", "")]
    public async Task TheLikelyProgramSaysSoWhereThereAreSeveral(string programs, string detail)
    {
        await NoProgramAsync(programs.Split('|'));

        var page = await OpenAsync();

        Assert.Equal(detail, Entries(page)[^1].Detail);
        Assert.All(
            Entries(page).SkipLast(1),
            entry => Assert.DoesNotContain("Probably", entry.Detail, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AGameWhoseFolderHoldsNoProgramHasNoRow()
    {
        await NoProgramAsync();

        var page = await OpenAsync();

        Assert.Equal((false, LaunchTexts.NoKnownProgram), (page.HasSection, page.Line));
    }

    [Theory]
    [InlineData("a try with one program", false)]
    [InlineData("a try with two", true)]
    [InlineData("a direct game", false)]
    [InlineData("a head that starts no games", false)]
    [InlineData("a failed scan", false)]
    [InlineData("an entry that cannot be read", false)]
    public async Task TheRowStandsWhereAChoiceMayHelp(string state, bool offered)
    {
        await TriableAsync();
        if (state == "a direct game")
        {
            await _games.Files.DeviceAsync(Id, steamApi: false, steamStub: false);
        }

        Listed(state == "a try with one program" ? ["Orchard.exe"] : ["Orchard.exe", "Tool.exe"]);
        if (state == "a failed scan")
        {
            _classification.SetLatest(Id, new SteamScan(Id, "build 1", null) { Programs = ["a.exe", "b.exe"] });
        }

        if (state == "an entry that cannot be read")
        {
            await File.WriteAllTextAsync(DeviceFile(), """{"somethingNewer":1}""", Token);
        }

        var page = await OpenAsync(starts: state != "a head that starts no games");

        Assert.Equal(offered, page.OffersPrograms);
        Assert.Equal(offered ? "Orchard.exe" : string.Empty, page.Program.Value);
        Assert.Equal(offered ? 2 : 0, page.Program.Menu.Sum(section => section.Count));
    }

    [Fact]
    public async Task ChoosingAProgramSavesItChecksTheFilesWithItAndOffersTheTry()
    {
        await NoProgramAsync("a.exe", "tools/b.exe");
        var page = await OpenAsync();
        var check = _classification.Hold();
        Rescans("a.exe", "tools/b.exe");

        var choosing = RunAsync(Entries(page)[1].Command);
        await _classification.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);

        // While the files are checked, nothing can be chosen or started.
        Assert.Equal((TitleTexts.Checking, false, true, false), (page.Line, page.CanAct, page.IsBusy, page.HasSection));
        Assert.Empty(page.ActionMenu);
        check.SetResult();
        await choosing;

        Assert.Equal("tools/b.exe", await ProgramAsync());
        Assert.Equal([Id], _classification.Calls);
        Assert.Equal(
            (TitleAction.Start, true, LaunchTexts.MaybeProtectedCanBeTried, true, "b.exe", true),
            (page.Action, page.CanAct, page.Line, page.OffersPrograms, page.Program.Value, page.OffersSwitch));
        Assert.Equal([(false, string.Empty), (true, "tools")], Entries(page).Select(entry => (entry.IsChecked, entry.Detail)));
        Assert.Empty(page.ActionMenu);
    }

    // Where the title has a program of its own, choosing it takes the choice back, and a tap on the
    // one that is ticked changes nothing.
    [Fact]
    public async Task TheTitlesOwnProgramTakesTheChoiceBack()
    {
        await TriableAsync();
        Listed("Orchard.exe", "Tool.exe");
        var page = await OpenAsync();
        Rescans("Orchard.exe", "Tool.exe");

        await RunAsync(Entries(page)[0].Command);
        Assert.Empty(_classification.Calls);

        await RunAsync(Entries(page)[1].Command);
        Assert.Equal(("Tool.exe", "Tool.exe"), (await ProgramAsync(), page.Program.Value));

        await RunAsync(Entries(page)[1].Command);
        Assert.Equal([Id], _classification.Calls);

        await RunAsync(Entries(page)[0].Command);
        Assert.Equal((null, "Orchard.exe"), (await ProgramAsync(), page.Program.Value));
        Assert.Equal([Id, Id], _classification.Calls);
    }

    // Without a program of its own, only the ticked entry itself can take the choice back.
    [Fact]
    public async Task ATapOnTheTickedProgramTakesItBackWhereNoneIsKnownOtherwise()
    {
        await NoProgramAsync("a.exe", "tools/b.exe");
        var page = await OpenAsync();
        Rescans("a.exe", "tools/b.exe");
        await RunAsync(Entries(page)[0].Command);
        Assert.Equal("a.exe", await ProgramAsync());

        await RunAsync(Entries(page)[0].Command);

        Assert.Null(await ProgramAsync());
        Assert.Equal((TitleAction.ChooseProgram, TitlePageTexts.NotChosenYet), (page.Action, page.Program.Value));
    }

    [Fact]
    public async Task AProgramThatCannotBeSavedSaysSoAndNothingIsChecked()
    {
        await NoProgramAsync("a.exe", "b.exe");
        var page = await OpenAsync();

        // The save writes beside the file first, which a folder of that name stops.
        Directory.CreateDirectory(DeviceFile() + ".tmp");

        await RunAsync(Entries(page)[0].Command);

        Assert.Equal(
            (SettingsTexts.SaveFailed, TitlePageTexts.NotChosenYet, true),
            (page.Line, page.Program.Value, page.Program.CanChange));
        Assert.Empty(_classification.Calls);
        var line = Assert.Single(_fixture.Fakes.Log.Lines, line => line.Message.StartsWith("Saving the chosen", StringComparison.Ordinal));
        Assert.Equal("Saving the chosen program failed with UnauthorizedAccessException.", line.Message);
    }

    // The scan takes a choice back whose file has gone meanwhile, and the page shows what is left.
    [Fact]
    public async Task AChosenFileThatIsGoneLeavesThePageWithoutAProgram()
    {
        await NoProgramAsync("a.exe", "b.exe");
        var page = await OpenAsync();
        _classification.OnClassify = async _ =>
        {
            await _games.Files.DeviceAsync(Id, steamApi: true, steamStub: false);
            Listed("b.exe");
        };

        await RunAsync(Entries(page)[0].Command);

        Assert.Equal((TitleAction.ChooseProgram, TitlePageTexts.NotChosenYet), (page.Action, page.Program.Value));
        Assert.Equal(["b.exe"], page.ActionMenu.Single().Select(entry => entry.Text));
    }

    [Fact]
    public async Task AMenuEntryOfAFileThatTheLatestScanDoesNotListSavesNothing()
    {
        await NoProgramAsync("a.exe", "b.exe");
        var page = await OpenAsync();
        var gone = Entries(page)[0].Command;
        Listed("b.exe");
        _fixture.Publish(SteamSamples.State([Installed with { Size = 1 }]));
        await _classification.ClassifyAsync(Id, Token);
        _classification.Raise(Id);

        await RunAsync(gone);

        Assert.Null(await ProgramAsync());
    }

    [Fact]
    public async Task APageThatIsLeftWhileTheChosenProgramIsCheckedEndsTheCheck()
    {
        await NoProgramAsync("a.exe", "b.exe");
        var page = await OpenAsync();
        _classification.Hold();

        var choosing = RunAsync(Entries(page)[0].Command);
        await _classification.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
        page.NotifyHidden();
        await choosing.WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.True(_classification.LastToken.IsCancellationRequested);
        Assert.Equal("a.exe", await ProgramAsync());
    }

    [Fact]
    public async Task AStartFromTheShelfOfAGameWithoutAProgramNeitherAsksNorStarts()
    {
        await NoProgramAsync("a.exe", "b.exe");

        var page = await OpenAsync(mayStart: () => true);
        await page.StartFromTheShelf.WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.Equal(
            (null, GameLaunchPhase.Idle, TitleAction.ChooseProgram),
            (page.Question, _games.Controller.Phase, page.Action));
    }

    [Fact]
    public async Task ARedrawKeepsTheCommandsOfTheMenu()
    {
        await NoProgramAsync("a.exe", "b.exe");
        var page = await OpenAsync();
        var before = Entries(page).Select(entry => entry.Command).ToList();

        _fixture.Publish(SteamSamples.State([Installed with { Size = 1 }]));

        Assert.Equal(before, Entries(page).Select(entry => entry.Command));
        Assert.All(before, command => Assert.IsAssignableFrom<IAsyncRelayCommand>(command));
    }

    private static IReadOnlyList<ShelfMenuItem> Entries(TitlePageViewModel page) => Assert.Single(page.Program.Menu);

    private string DeviceFile() => Path.Combine(_games.Workspace.Storage.PathOf(StorageLayout.Compat), $"steam-{Id}.json");

    private async Task<string?> ProgramAsync() =>
        (await _games.Files.Database.Device.LoadAsync(TitleId.Steam(Id), Token)).Entry?.Executable?.Path;

    // A game of the app as it ships whose program nothing names, with a scan of this run that found
    // these.
    private async Task NoProgramAsync(params string[] programs)
    {
        AsShipped();
        await _games.Files.DeviceAsync(Id, steamApi: true, steamStub: false);
        Listed(programs);
        _fixture.Library.Publish(SteamSamples.State([Installed]));
    }

    // The result of a scan of this run that found these programs.
    private void Listed(params string[] programs) =>
        _classification.SetLatest(
            Id,
            new SteamScan(Id, "build 1", new ClassificationResult(
                new DrmClassification { SteamApi = true, SteamStub = false, Ceg = CegStatus.Unknown }, [], null))
            {
                Programs = programs,
            });

    // A check that stores what it finds of the program that is named now, as the classifier does.
    private void Rescans(params string[] programs) =>
        _classification.OnClassify = async _ =>
        {
            var device = _games.Files.Database.Device;
            var entry = (await device.LoadAsync(TitleId.Steam(Id), Token)).Entry!;
            await device.SaveAsync(
                entry with { Drm = new DrmClassification { SteamApi = true, SteamStub = false, Ceg = CegStatus.Unknown } },
                Token);
            Listed(programs);
        };
}
