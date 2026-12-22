// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// S8.0.1: the offer of Valve's client packages on the page of a Dock title, at a phone's size, and what
// the game screen shows until a process of the title runs (docs/design/dock-host.md sections 4.1 and 4.3).
public sealed class SteamTitleDockPageTests : IDisposable
{
    private const uint Id = SteamSamples.FirstId;

    private readonly GameFixture _games = new(steamSource: true, dock: true);
    private readonly SteamCompatFiles _files;

    public SteamTitleDockPageTests() => _files = new SteamCompatFiles(_games.Workspace);

    private FakeDock Dock => _games.Dock!;

    public void Dispose() => _games.Dispose();

    [AvaloniaFact]
    public async Task TheOfferIsATapAwayAndTheDownloadCanBeCancelled()
    {
        using var warnings = AvaloniaWarnings.Record();
        Dock.PackageGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (harness, page) = await OpenAsync();
        using var _ = harness;

        Assert.Contains(DockTexts.Offer(FakeDock.PackageSize), ShellHarness.TextsIn(page));
        Assert.Equal(["Download (3.1 MB)"], LaunchButtons(page));
        Assert.True(SteamPageKit.Button(page, "DockDownload").Bounds.Height >= 44);
        Assert.False(SteamPageKit.IsShown(page, "DockProgress"));
        Assert.Empty(Dock.Requests);

        var offer = SteamPageKit.Button(page, "DockDownload");
        SteamPageKit.Tap(harness, offer);
        harness.Flush();

        // The button keeps its place, disabled, so a second tap there cancels nothing.
        Assert.Equal(["Download (3.1 MB)", "Cancel"], LaunchButtons(page));
        Assert.False(offer.IsEffectivelyEnabled);
        Assert.True(SteamPageKit.Button(page, "DockCancel").Bounds.Height >= 44);
        Assert.True(SteamPageKit.IsShown(page, "DockProgress"));
        Assert.Equal("0 B of 3.1 MB", SteamPageKit.Named<TextBlock>(page, "DockProgressText").Text);

        SteamPageKit.Tap(harness, SteamPageKit.Button(page, "DockCancel"));
        await EndOfDownloadAsync(page);
        harness.Flush();

        Assert.Equal(["Download (3.1 MB)"], LaunchButtons(page));
        Assert.True(offer.IsEffectivelyEnabled);
        Assert.False(SteamPageKit.IsShown(page, "DockProgress"));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task ADownloadThatEndedBringsPlay()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (harness, page) = await OpenAsync();
        using var _ = harness;

        SteamPageKit.Tap(harness, SteamPageKit.Button(page, "DockDownload"));
        await EndOfDownloadAsync(page);
        harness.Flush();

        Assert.Equal(["Play", "Graphics settings"], LaunchButtons(page));
        Assert.Contains(DockTexts.StartsWithSteam, ShellHarness.TextsIn(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task AFailedDownloadShowsItsReason()
    {
        using var warnings = AvaloniaWarnings.Record();
        Dock.Failures["Package"] = new IOException("The test fails the transfer.");
        var (harness, page) = await OpenAsync();
        using var _ = harness;
        Assert.False(SteamPageKit.IsShown(page, "DockNote"));

        SteamPageKit.Tap(harness, SteamPageKit.Button(page, "DockDownload"));
        await EndOfDownloadAsync(page);
        harness.Flush();

        Assert.Equal(DockTexts.DownloadFailed, SteamPageKit.Named<TextBlock>(page, "DockNote").Text);
        Assert.True(SteamPageKit.IsShown(page, "DockNote"));
        Assert.Empty(warnings.Entries);
    }

    // Until a process of the title runs, the screen says what happens, and the menu offers the stop.
    [Fact]
    public async Task TheGameScreenSaysThatSteamPreparesTheGameUntilItRuns()
    {
        Dock.StorePackage();
        await _files.DockAsync(Id);
        await PrepareAsync();
        using var overlay = new GameOverlayViewModel(_games.Controller, _games.Monitor, _games.Input);

        await _games.Controller.LaunchAsync(TitleId.Steam(Id), CancellationToken.None);

        Assert.True(overlay.IsRunning);
        Assert.Equal(DockTexts.PreparingGame, overlay.StatusText);

        _games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessStarted, 0, 8, FakeDock.TitleAddress));

        Assert.True(overlay.IsRunning);
        Assert.Empty(overlay.StatusText);
    }

    private static string[] LaunchButtons(SteamTitleDetailsPage page) =>
        [.. SteamPageKit.Named<WrapPanel>(page, "LaunchActions").GetVisualDescendantsOf<Button>()
            .Where(button => button.IsEffectivelyVisible)
            .Select(button => (string)button.Content!)];

    // The download's own task, which a tap started and nothing on the page awaits.
    private static Task EndOfDownloadAsync(SteamTitleDetailsPage page) =>
        (((SteamTitleDetailsViewModel)page.DataContext!).DownloadDockCommand.ExecutionTask
            ?? throw new InvalidOperationException("The tap did not start the download."))
        .WaitAsync(TimeSpan.FromSeconds(10));

    private Task PrepareAsync() =>
        _games.PrepareSteamAsync(Id, new SteamLaunchDecision(SteamLaunchVerdict.Dock, [SteamLaunchReason.NeedsDockPath]));

    private async Task<(ShellHarness Harness, SteamTitleDetailsPage Page)> OpenAsync()
    {
        await _files.DockAsync(Id);
        await PrepareAsync();
        var title = SteamSamples.Installed(Id, "Lantern Test App");
        var fakes = _games.Fakes;
        fakes.UseSteamLibrary = true;
        fakes.UseSteamClassification = true;
        fakes.Compat = _files.Database;
        SteamPageKit.SignIn(fakes);
        fakes.SteamLibrary.Publish(SteamSamples.State([title]));
        var harness = SteamPageKit.Show(fakes);
        await SteamPageKit.PushAsync(harness, new SteamTitleDetailsViewModel(Id, title.Name, fakes.ToSteamLibraryServices()!, fakes.Log));
        return (harness, harness.Page<SteamTitleDetailsPage>());
    }
}
