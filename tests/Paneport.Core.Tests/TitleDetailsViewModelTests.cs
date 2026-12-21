// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.SteamLibraryPages;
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

    // The page stays on screen through the launch, and the title's folder and its declaration must hold
    // until the session has started.
    [Fact]
    public async Task ARemovalAndARevocationDoNothingWhileTheTitlesOwnLaunchIsLive()
    {
        using var fixture = new SteamGameFixture();
        var (id, details) = await OpenAsync(fixture);
        details.AskRemovalCommand.Execute(null);
        Assert.True(details.ConfirmsRemoval);
        fixture.Prefixes.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var launch = details.LaunchCommand.ExecuteAsync(null);
        await WaitForAsync(() => fixture.Controller.Phase == GameLaunchPhase.Preparing);

        Assert.True(details.IsLaunchLive);
        Assert.False(details.ConfirmsRemoval);
        Assert.False(details.AskRemovalCommand.CanExecute(null));
        Assert.False(details.RemoveCommand.CanExecute(null));
        Assert.False(details.RevokeCommand.CanExecute(null));
        Assert.False(details.DeclareCommand.CanExecute(null));

        details.AskRemovalCommand.Execute(null);
        await details.RemoveCommand.ExecuteAsync(null);
        await details.RevokeCommand.ExecuteAsync(null);
        await details.DeclareCommand.ExecuteAsync(null);

        Assert.False(details.ConfirmsRemoval);
        Assert.False(details.IsRemoved);
        Assert.True(details.IsDeclared);
        Assert.True(Directory.Exists(fixture.Workspace.Importer.InstallFolderOf(id)));
        var loaded = await fixture.Workspace.Compat.LoadAsync(id, Token);
        Assert.NotNull(loaded.Device.Entry);
        Assert.True(LaunchRefusal.IsDeclared(loaded));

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
    public async Task ARemovalAndARevocationWorkAgainOnceTheLaunchHasEnded(string how)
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
        Assert.True(details.RevokeCommand.CanExecute(null));
        Assert.True(details.AskRemovalCommand.CanExecute(null));

        await details.RevokeCommand.ExecuteAsync(null);
        Assert.False(details.IsDeclared);

        details.AskRemovalCommand.Execute(null);
        Assert.True(details.ConfirmsRemoval);
        await details.RemoveCommand.ExecuteAsync(null);

        Assert.True(details.IsRemoved);
        Assert.False(Directory.Exists(fixture.Workspace.Importer.InstallFolderOf(id)));
    }

    private static async Task<(TitleId Id, TitleDetailsViewModel Details)> OpenAsync(SteamGameFixture fixture)
    {
        var id = await fixture.Workspace.ImportAsync("Orchard", "clean");
        await fixture.Workspace.Importer.DeclareNoCegAsync(id, true, Token);
        var title = new Title(id, "Orchard", InstallState.Installed, LaunchPath.Direct);
        var details = new TitleDetailsViewModel(new TitleViewModel(title), fixture.Fakes.Log, fixture.Games);
        await details.LoadAsync(Token);
        details.NotifyShown();
        Assert.True(details.CanLaunch);
        return (id, details);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < until, "The condition did not hold in time.");
            await Task.Delay(10, Token);
        }
    }
}
