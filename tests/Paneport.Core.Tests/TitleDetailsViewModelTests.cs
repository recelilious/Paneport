// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Controls;
using Paneport.Core.Tests.Library;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests;

public sealed class TitleDetailsViewModelTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ShowsTheTitleUnderItsName()
    {
        var title = new TitleViewModel(TestTitles.LongName);

        var details = new TitleDetailsViewModel(title, new RecordingLog());

        Assert.Same(title, details.Title);
        Assert.Equal(TestTitles.LongName.Name, details.Header);
    }

    // A preset can be made while the page is open, in the game's own menu.
    [Fact]
    public async Task TheQuestionBeforeARemovalNamesTheControlPresetsThatGoWithTheTitle()
    {
        using var fixture = new SteamGameFixture();
        var (id, details) = await OpenAsync(fixture);
        details.AskRemovalCommand.Execute(null);
        Assert.Equal(TitleTexts.RemovalQuestion, details.RemovalQuestion);
        details.KeepTitleCommand.Execute(null);
        await fixture.Workspace.Presets.SaveAsync(new(ControlPresetNames.NewOwn(), id, TestPresets.Orchard), Token);

        Assert.PropertyChanged(
            details, nameof(details.RemovalQuestion), () => details.AskRemovalCommand.Execute(null));

        Assert.Equal($"{TitleTexts.RemovalQuestion} {TitlePageTexts.OwnControlPresetsGo}", details.RemovalQuestion);
    }

    // The page stays on screen through the launch, and the title's folder and its program must hold until
    // the session has started.
    [Fact]
    public async Task ARemovalAndAChangeOfTheProgramDoNothingWhileTheTitlesOwnLaunchIsLive()
    {
        using var fixture = new SteamGameFixture();
        var (id, details) = await OpenAsync(fixture);
        details.SelectedProgram = "bin/orchard.exe";
        Assert.True(details.ChangeProgramCommand.CanExecute(null));
        details.AskRemovalCommand.Execute(null);
        Assert.True(details.ConfirmsRemoval);
        fixture.Prefixes.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var launch = details.LaunchCommand.ExecuteAsync(null);
        await WaitForAsync(() => fixture.Controller.Phase == GameLaunchPhase.Preparing);

        Assert.True(details.IsLaunchLive);
        Assert.False(details.ConfirmsRemoval);
        Assert.False(details.AskRemovalCommand.CanExecute(null));
        Assert.False(details.RemoveCommand.CanExecute(null));
        Assert.False(details.ChangeProgramCommand.CanExecute(null));

        details.AskRemovalCommand.Execute(null);
        await details.RemoveCommand.ExecuteAsync(null);
        await details.ChangeProgramCommand.ExecuteAsync(null);

        Assert.False(details.ConfirmsRemoval);
        Assert.False(details.IsRemoved);
        Assert.True(Directory.Exists(fixture.Workspace.Importer.InstallFolderOf(id)));
        var loaded = await fixture.Workspace.Compat.LoadAsync(id, Token);
        Assert.Equal("game.exe", loaded.Device.Entry!.Executable!.Path);

        fixture.Prefixes.Gate.SetResult();
        await launch;

        Assert.Equal(GameLaunchPhase.Running, fixture.Controller.Phase);
        Assert.Equal(["Show", "Start", "Launch"], fixture.Session.Calls);
        Assert.Equal(fixture.Workspace.Importer.InstallFolderOf(id), fixture.Session.Config!.ProgramFolder);
        Assert.True(details.IsLaunchLive);
    }

    [Theory]
    [InlineData("Refused")]
    [InlineData("Failed")]
    [InlineData("Ended")]
    public async Task ARemovalWorksAgainOnceTheLaunchHasEnded(string how)
    {
        using var fixture = new SteamGameFixture();
        var (id, details) = await OpenAsync(fixture);
        switch (how)
        {
            case "Refused":
                fixture.Fakes.Host.Budget = new MemoryBudget(
                    limitBytes: 900 * FakeRuntimeHost.BytesPerMegabyte,
                    availableBytes: 100 * FakeRuntimeHost.BytesPerMegabyte,
                    footprintBytes: 800 * FakeRuntimeHost.BytesPerMegabyte,
                    gameModeLevelReached: true);
                await fixture.Workspace.Device.UpdateAsync(id, entry => entry! with { MemoryEstimateMiB = 4000 }, Token);
                await details.LoadAsync(Token);
                break;
            case "Failed":
                fixture.Prefixes.Outcome = PrefixInstallOutcome.Failed;
                break;
        }

        await details.LaunchCommand.ExecuteAsync(null);

        if (how == "Ended")
        {
            Assert.True(details.IsLaunchLive);
            fixture.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 3, 7, 0));
            fixture.Dispatcher.RunPending();
        }

        Assert.Equal(Enum.Parse<GameLaunchPhase>(how), fixture.Controller.Phase);
        Assert.False(details.IsLaunchLive);
        Assert.True(details.AskRemovalCommand.CanExecute(null));

        details.AskRemovalCommand.Execute(null);
        Assert.True(details.ConfirmsRemoval);
        await details.RemoveCommand.ExecuteAsync(null);

        Assert.True(details.IsRemoved);
        Assert.False(Directory.Exists(fixture.Workspace.Importer.InstallFolderOf(id)));
    }

    // The refusal of an earlier launch was about the old program, so what the change says comes last.
    [Fact]
    public async Task AChangeOfTheProgramSaysWhatItDid()
    {
        using var fixture = new SteamGameFixture();
        var (id, details) = await OpenAsync(fixture);
        fixture.Prefixes.Outcome = PrefixInstallOutcome.Failed;
        await details.LaunchCommand.ExecuteAsync(null);
        Assert.Equal(GameLaunchPhase.Failed, fixture.Controller.Phase);
        Assert.True(details.OffersPrograms);
        Assert.Equal(["game.exe", "bin/orchard.exe"], details.Programs);
        Assert.Equal("game.exe", details.SelectedProgram);
        Assert.False(details.ChangeProgramCommand.CanExecute(null));

        details.SelectedProgram = "bin/orchard.exe";
        await details.ChangeProgramCommand.ExecuteAsync(null);

        Assert.Equal("The program was changed. The game's files stay as they are.", details.Status);
        Assert.Equal((true, string.Empty), (details.CanLaunch, details.Refusal));
        Assert.Equal("bin/orchard.exe", details.SelectedProgram);
        Assert.False(details.ChangeProgramCommand.CanExecute(null));
        Assert.Equal(
            "bin/orchard.exe",
            (await fixture.Workspace.Device.LoadAsync(id, Token)).Entry!.Executable!.Path);

        details.AskRemovalCommand.Execute(null);
        await details.RemoveCommand.ExecuteAsync(null);
        Assert.False(details.OffersPrograms);
    }

    // A change waits for the importer's other work, which can take minutes. The page shows the old
    // program until then, so nothing that is tapped in that time may count for the new one.
    [Fact]
    public async Task AChangeOfTheProgramLocksTheOtherActionsAndSaysThatItRuns()
    {
        using var fixture = new SteamGameFixture();
        var (id, details) = await OpenAsync(fixture);
        details.AskRemovalCommand.Execute(null);
        details.SelectedProgram = "bin/orchard.exe";
        using var busy = new BusyImporter(fixture.Workspace);

        var change = details.ChangeProgramCommand.ExecuteAsync(null);

        Assert.True(details.IsChangingProgram);
        Assert.Equal("Checking the program.", details.Status);
        Assert.False(details.ConfirmsRemoval);
        Assert.False(details.AskRemovalCommand.CanExecute(null));
        Assert.False(details.RemoveCommand.CanExecute(null));
        Assert.False(details.ChangeProgramCommand.CanExecute(null));

        details.AskRemovalCommand.Execute(null);
        var removal = details.RemoveCommand.ExecuteAsync(null);
        await busy.EndAsync();
        await Task.WhenAll(change, removal);

        var entry = (await fixture.Workspace.Device.LoadAsync(id, Token)).Entry!;
        Assert.Equal("bin/orchard.exe", entry.Executable!.Path);
        Assert.Equal((false, false, true), (details.IsChangingProgram, details.IsRemoved, details.CanLaunch));
        Assert.Equal("The program was changed. The game's files stay as they are.", details.Status);
        Assert.True(details.AskRemovalCommand.CanExecute(null));
    }

    // The launch waits for a change that began before it, and then starts what the change left.
    [Fact]
    public async Task ALaunchRightAfterAChangeNeverStartsTheOldProgram()
    {
        using var fixture = new SteamGameFixture();
        var (_, details) = await OpenAsync(fixture);
        details.SelectedProgram = "bin/orchard.exe";

        var change = details.ChangeProgramCommand.ExecuteAsync(null);
        await details.LaunchCommand.ExecuteAsync(null);
        await change;

        Assert.Equal(GameLaunchPhase.Running, fixture.Controller.Phase);
        Assert.Equal("bin/orchard.exe", fixture.Session.Config!.Program);
    }

    [Fact]
    public async Task ATitleWithOneProgramOffersNoOther()
    {
        using var fixture = new SteamGameFixture();
        var (id, details) = await OpenAsync(fixture);
        File.Delete(Path.Combine(fixture.Workspace.Importer.InstallFolderOf(id), "bin", "orchard.exe"));

        await details.LoadAsync(Token);

        Assert.False(details.OffersPrograms);
    }

    // The import page opens the title before anything has classified it, so the launch path that the page
    // shows has to follow.
    [Fact]
    public async Task ThePageShowsTheLaunchPathThatAnImportLeaves()
    {
        using var fixture = new SteamGameFixture();
        var id = await fixture.Workspace.ImportAsync("Orchard", "clean");
        var title = new TitleViewModel(new Title(id, "Orchard", InstallState.Installed, LaunchPath.Unclassified));
        var details = new TitleDetailsViewModel(title, fixture.Fakes.Log, fixture.Games);
        var changes = 0;
        title.PropertyChanged += (_, _) => changes++;

        await details.LoadAsync(Token);

        Assert.Equal(("Direct", "Installed", 1), (title.LaunchPathText, title.InstallStateText, changes));
        Assert.Equal((string.Empty, "Orchard"), (details.Refusal, details.Header));

        // The page shows what the library lists.
        Assert.Equal(Assert.Single(await fixture.Workspace.Library.GetTitlesAsync(Token)), title.Title);
    }

    [Fact]
    public async Task AChangeOfTheProgramAndMissingFilesReachTheTitleOnThePage()
    {
        using var fixture = new SteamGameFixture();
        var (id, details) = await OpenAsync(fixture);
        Assert.Equal("Direct", details.Title.LaunchPathText);
        var folder = fixture.Workspace.Importer.InstallFolderOf(id);
        await File.WriteAllBytesAsync(Path.Combine(folder, "steam_api64.dll"), [0x4D, 0x5A], Token);

        // A change reads the files again.
        details.SelectedProgram = "bin/orchard.exe";
        await details.ChangeProgramCommand.ExecuteAsync(null);
        Assert.Equal("Cannot start", details.Title.LaunchPathText);

        Directory.Delete(folder, recursive: true);
        await details.LoadAsync(Token);
        Assert.Equal("Not installed", details.Title.InstallStateText);
    }

    // Each launch reads the title's files again, so its refusal can be news to the page.
    [Fact]
    public async Task ALaunchThatFindsChangedFilesBringsThePageUpToDate()
    {
        using var fixture = new SteamGameFixture();
        var (id, details) = await OpenAsync(fixture);
        var marker = Path.Combine(fixture.Workspace.Importer.InstallFolderOf(id), "steam_api64.dll");
        await File.WriteAllBytesAsync(marker, [0x4D, 0x5A], Token);

        await details.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(GameLaunchPhase.Refused, fixture.Controller.Phase);
        Assert.Equal("Cannot start", details.Title.LaunchPathText);
        Assert.False(details.CanLaunch);

        // The reasons are on the page once.
        Assert.Equal((fixture.Controller.Message, string.Empty), (details.Refusal, details.Status));
    }

    // An older version stored true for what it could not rule out, which refused such a title. The files are
    // read once more before the page shows that record, and the page does not wait for the importer's other
    // work.
    [Fact]
    public async Task AnOlderRecordThatRefusedForADoubtIsCheckedAndThenStarts()
    {
        using var fixture = new SteamGameFixture();
        var id = await fixture.Workspace.ImportAsync("Orchard", "clean");
        await StoreAsOlderAsync(fixture, id);
        using var busy = new BusyImporter(fixture.Workspace);
        var details = PageOf(fixture, id);
        var launchable = new List<bool>();
        details.PropertyChanged += (_, _) => launchable.Add(details.CanLaunch);

        await details.LoadAsync(Token);

        Assert.Equal((true, false), (details.IsCheckingFiles, details.CanLaunch));
        Assert.DoesNotContain(true, launchable);
        Assert.False(details.FilesCheck.IsCompleted);

        await busy.EndAsync();
        await details.FilesCheck;

        Assert.Equal((false, true, string.Empty), (details.IsCheckingFiles, details.CanLaunch, details.Refusal));
        var drm = (await fixture.Workspace.Device.LoadAsync(id, Token)).Entry!.Drm!;
        Assert.Equal((false, false), (drm.SteamApi, drm.SteamStub));
    }

    [Theory]
    [InlineData("steam-api-file", false)]
    [InlineData("wrapper", true)]
    public async Task WhatWasReallyFoundStaysAfterTheCheck(string kind, bool canLaunch)
    {
        using var fixture = new SteamGameFixture();
        var id = await fixture.Workspace.ImportAsync("Orchard", kind);
        var before = (await fixture.Workspace.Device.LoadAsync(id, Token)).Entry!.Drm;
        var details = PageOf(fixture, id);

        await details.LoadAsync(Token);
        await details.FilesCheck;

        Assert.Equal((false, canLaunch), (details.IsCheckingFiles, details.CanLaunch));
        Assert.Equal(before, (await fixture.Workspace.Device.LoadAsync(id, Token)).Entry!.Drm);
    }

    // The check ends with the page. A later load of it checks again.
    [Fact]
    public async Task APageLeftDuringTheCheckChecksWhenItLoadsAgain()
    {
        using var fixture = new SteamGameFixture();
        var id = await fixture.Workspace.ImportAsync("Orchard", "clean");
        await StoreAsOlderAsync(fixture, id);
        var busy = new BusyImporter(fixture.Workspace);
        var details = PageOf(fixture, id);
        using var left = new CancellationTokenSource();
        await details.LoadAsync(left.Token);

        await left.CancelAsync();
        await details.FilesCheck;

        Assert.Equal((false, false), (details.IsCheckingFiles, details.CanLaunch));
        await busy.EndAsync();
        busy.Dispose();

        await details.LoadAsync(Token);
        await details.FilesCheck;

        Assert.True(details.CanLaunch);
    }

    // With the program gone nothing can be read, so the page keeps what is stored.
    [Theory]
    [InlineData("program")]
    [InlineData("folder")]
    public async Task AnOlderRecordOfATitleWithMissingFilesStaysAsItIs(string gone)
    {
        using var fixture = new SteamGameFixture();
        var id = await fixture.Workspace.ImportAsync("Orchard", "clean");
        await StoreAsOlderAsync(fixture, id);
        var folder = fixture.Workspace.Importer.InstallFolderOf(id);
        if (gone == "program")
        {
            File.Delete(Path.Combine(folder, "game.exe"));
        }
        else
        {
            Directory.Delete(folder, recursive: true);
        }

        var details = PageOf(fixture, id);
        await details.LoadAsync(Token);
        await details.FilesCheck;

        Assert.Equal((false, false), (details.IsCheckingFiles, details.CanLaunch));
        Assert.Contains(LaunchTexts.SteamApiTrue, details.Refusal, StringComparison.Ordinal);
    }

    // Two readings of the page can overlap, and the one that began first can answer last.
    [Theory]
    [InlineData("entry")]
    [InlineData("folder")]
    public async Task AnOlderReadingNeverReplacesANewerOne(string changed)
    {
        using var fixture = new SteamGameFixture();
        var (id, details) = await OpenAsync(fixture);
        var held = new HeldContext();
        var older = held.Start(() => details.LoadAsync(Token));
        await held.AnswerAsync();
        if (changed == "entry")
        {
            await fixture.Workspace.Importer.ChangeProgramAsync(id, "bin/orchard.exe", Token);
        }
        else
        {
            // The older reading has its entry, and now reads the folder. What it reads can be there at once, and then
            // it goes on without a turn of its own and is through already, so it begins again.
            held.RunOne();
            for (var turns = 0; older.IsCompleted; turns++)
            {
                Assert.True(turns < 100, "The reading never waited for the folder.");
                older = held.Start(() => details.LoadAsync(Token));
                await held.AnswerAsync();
                held.RunOne();
            }

            await held.AnswerAsync();
            fixture.Workspace.AddProgram(id, "late.exe");
        }

        await details.LoadAsync(Token);
        await held.FinishAsync(older);

        if (changed == "entry")
        {
            Assert.Equal("bin/orchard.exe", details.SelectedProgram);
        }
        else
        {
            Assert.Contains("late.exe", details.Programs);
        }
    }

    // The title has a second program beside its main one.
    private static async Task<(TitleId Id, TitleDetailsViewModel Details)> OpenAsync(SteamGameFixture fixture)
    {
        var id = await fixture.Workspace.ImportAsync("Orchard", "clean");
        fixture.Workspace.AddProgram(id, "bin/orchard.exe");
        var details = PageOf(fixture, id);
        await details.LoadAsync(Token);
        details.NotifyShown();
        Assert.True(details.CanLaunch);
        return (id, details);
    }

    private static TitleDetailsViewModel PageOf(SteamGameFixture fixture, TitleId id)
    {
        var title = new Title(id, "Orchard", InstallState.Installed, LaunchPath.Direct);
        return new(new TitleViewModel(title), fixture.Fakes.Log, fixture.Games);
    }

    // The record as a version wrote it that stored true for what it could not rule out.
    private static async Task StoreAsOlderAsync(SteamGameFixture fixture, TitleId id) => await fixture.Workspace.Device.UpdateAsync(
        id, entry => entry! with { Drm = entry.Drm! with { SteamApi = true, SteamStub = true } }, Token);

    // Keeps what is to go on after a wait until the test lets it, as a UI thread that is busy does.
    private sealed class HeldContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Call, object? State)> _held = new();

        public override void Post(SendOrPostCallback d, object? state) => _held.Enqueue((d, state));

        public Task Start(Func<Task> work)
        {
            var before = Current;
            SetSynchronizationContext(this);
            try
            {
                return work();
            }
            finally
            {
                SetSynchronizationContext(before);
            }
        }

        // Until a wait has ended.
        public Task AnswerAsync() => WaitForAsync(() => !_held.IsEmpty);

        public void RunOne()
        {
            Assert.True(_held.TryDequeue(out var next));
            _ = Start(() =>
            {
                next.Call(next.State);
                return Task.CompletedTask;
            });
        }

        public async Task FinishAsync(Task work)
        {
            while (!work.IsCompleted)
            {
                await AnswerAsync();
                RunOne();
            }

            await work;
        }
    }

    // Keeps the importer at work on another folder, so that what is asked of it next waits its turn.
    internal sealed class BusyImporter : IDisposable
    {
        private readonly ManualResetEventSlim _end = new();
        private readonly Task _look;

        public BusyImporter(ImportWorkspace workspace)
        {
            workspace.FreeSpace = () =>
            {
                _end.Wait(TimeSpan.FromSeconds(30));
                return long.MaxValue / 2;
            };
            _look = workspace.Importer.InspectAsync(workspace.Outside("Meadow", "clean"), Token);
        }

        public Task EndAsync()
        {
            _end.Set();
            return _look;
        }

        public void Dispose()
        {
            _end.Set();
            _end.Dispose();
        }
    }

    internal static async Task WaitForAsync(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < until, "The condition did not hold in time.");
            await Task.Delay(10, Token);
        }
    }
}
