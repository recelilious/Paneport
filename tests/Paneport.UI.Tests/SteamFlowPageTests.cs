// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Launch;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// The pages over the real library manager, classifier and launch flow (SteamFlow), on a phone-sized
// window: a user finds a Steam game in the library, installs it, updates it and starts it. The rules
// between the parts are in Paneport.Core.Tests, SteamFlowTests.
public sealed class SteamFlowPageTests : IAsyncDisposable
{
    private readonly FakeServices _fakes = new();
    private readonly SteamFlow _flow;

    public SteamFlowPageTests() => _flow = new SteamFlow(_fakes);

    public async ValueTask DisposeAsync() => await _flow.DisposeAsync();

    [AvaloniaFact]
    public async Task AUserInstallsAndStartsAGameAndAnUpdateWithTheSteamApiEndsThat()
    {
        using var warnings = AvaloniaWarnings.Record();
        _flow.Review();
        _flow.Offer(SteamFlow.Clean(), build: 100);
        _flow.LogOn();
        var run = await _flow.StartAsync();
        _fakes.RealSteamLibrary = run.Services;
        _fakes.ImportedTitles = _flow.Workspace.Library;
        using var harness = SteamPageKit.Show(_fakes);
        await harness.StartedAsync();
        await UntilAsync(harness, () => SteamPageKit.Rows(harness.View).Any(), "the game in the library");

        SteamPageKit.Tap(harness, SteamPageKit.Rows(harness.View).Single());
        await UntilAsync(harness, () => harness.Shell.CurrentPage is SteamTitleDetailsViewModel, "the game's page");
        var page = harness.Page<SteamTitleDetailsPage>();
        Assert.False(SteamPageKit.IsShown(page, "Play"));
        SteamPageKit.Tap(harness, SteamPageKit.Button(page, "Install"));
        await UntilAsync(harness, () => SteamPageKit.Button(page, "Play").IsEffectivelyEnabled, "Play");
        Assert.Contains(SteamTitleDetailsViewModel.StartsDirectly, ShellHarness.TextsIn(page));
        Assert.False(SteamPageKit.IsShown(page, "Install"));

        // The update that is known now stands before the start, and what it brings ends the direct start.
        _flow.Offer(SteamFlow.WithSteamApi(), build: 101);
        _flow.Source.RaiseLicensesChanged();
        await UntilAsync(harness, () => SteamPageKit.IsShown(page, "Update"), "the update");
        Assert.False(SteamPageKit.IsShown(page, "Play"));
        SteamPageKit.Tap(harness, SteamPageKit.Button(page, "Update"));
        await UntilAsync(harness, () => ShellHarness.TextsIn(page).Contains(SteamTitleDetailsViewModel.NeedsDock), "the Dock path");
        Assert.False(SteamPageKit.IsShown(page, "Play"));
        Assert.Contains(SteamLaunchDecision.TextOf(SteamLaunchReason.SteamApiFound), ShellHarness.TextsIn(page));

        // The next update takes it out again, and the game starts.
        _flow.Offer(SteamFlow.Clean(manifestId: 3), build: 102);
        _flow.Source.RaiseLicensesChanged();
        await UntilAsync(harness, () => SteamPageKit.IsShown(page, "Update"), "the second update");
        SteamPageKit.Tap(harness, SteamPageKit.Button(page, "Update"));
        await UntilAsync(harness, () => SteamPageKit.Button(page, "Play").IsEffectivelyEnabled, "Play again");
        SteamPageKit.Tap(harness, SteamPageKit.Button(page, "Play"));
        await UntilAsync(harness, () => run.Controller.Phase == GameLaunchPhase.Running, "the running game");

        Assert.Equal(["Show", "Start", "Launch"], run.Session.Calls);
        Assert.Equal("102", run.Session.Config!.GameBuild);
        Assert.False(SteamPageKit.Button(page, "Play").IsEffectivelyEnabled);
        Assert.Empty(warnings.Entries);
    }

    // Runs the UI thread until the condition holds. The time only ends a test that would never finish.
    private static async Task UntilAsync(ShellHarness harness, Func<bool> condition, string what)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (true)
        {
            harness.Flush();
            if (condition())
            {
                return;
            }

            Assert.False(timeout.IsCancellationRequested, $"The pages never showed {what}: {string.Join(" | ", ShellHarness.TextsIn(harness.View))}");
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }
}
