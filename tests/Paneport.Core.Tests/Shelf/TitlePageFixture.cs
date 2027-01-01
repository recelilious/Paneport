// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

// The services and the pages of the tests of a Steam title's page.
public sealed partial class SteamTitlePageTests
{
    private const uint Id = SteamSamples.FirstId;
    private const string Name = "Lantern Test App";

    private readonly SteamPageFixture _fixture = new();
    private SteamGameFixture _games = new(dock: true);
    private readonly FakeSteamClassification _classification = new();
    private int _downloadsShown;
    private int _asksOfSteam;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SteamTitle Installed => SteamSamples.Installed(Id, Name);

    private static SteamTitle Updated => SteamSamples.WithState(Installed, InstallState.UpdatePending) with { IsUpdatePending = true };

    public void Dispose() => _games.Dispose();

    private async Task DirectAsync()
    {
        await _games.Files.DirectAsync(Id);
        await _games.PrepareDirectAsync(Id);
        _fixture.Library.Publish(SteamSamples.State([Installed]));
    }

    private async Task DockAsync()
    {
        await _games.Files.DockAsync(Id);
        await _games.PrepareAsync(Id, new SteamLaunchDecision(SteamLaunchVerdict.Dock, [SteamLaunchReason.NeedsDockPath]));
        _fixture.Library.Publish(SteamSamples.State([Installed]));
    }

    private static Task RunAsync(System.Windows.Input.ICommand command) =>
        ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)command).ExecuteAsync(null);

    // Completes when the download of Steam's software ends. The page's command does not wait for it.
    private Task SoftwareDownloadEnds()
    {
        var download = _games.Dock!.Services.Download;
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        download.Changed += (_, _) =>
        {
            if (!download.IsRunning)
            {
                ended.TrySetResult();
            }
        };
        return ended.Task;
    }

    // Shows the page as its stack does: shown first, then loaded. mayStart is for a tap on Start on the shelf.
    private async Task<TitlePageViewModel> OpenAsync(
        bool starts = true, bool classifierFailed = false, Func<bool>? mayStart = null)
    {
        var services = new SteamLibraryServices(_fixture.Library, _fixture.Dispatcher, _games.Files.Database, _fixture.Time)
        {
            Classification = classifierFailed ? null : _classification,
            ClassificationFailed = classifierFailed,
            Games = starts ? _games.Games : null,
        };
        var log = _fixture.Fakes.Log;
        var model = new SteamTitleDetailsViewModel(Id, Name, services, log, _fixture.Navigator, session: _fixture.Steam);
        var side = new SteamTitleSide(
            model,
            services,
            () => _downloadsShown++,
            token => _fixture.Navigator.PushAsync(
                new SignInViewModel(_fixture.Steam, _fixture.Dispatcher, _fixture.Navigator, log), token),
            () =>
            {
                _asksOfSteam++;
                return Task.CompletedTask;
            });
        var settings = new TitleSettingsViewModel(
            TitleId.Steam(Id), Name, _games.Files.Database, 60, null, _fixture.Navigator, log);
        var developer = new DeveloperMode(_fixture.Fakes.Settings, log);
        var page = new TitlePageViewModel(
            TitleId.Steam(Id), Name, side, settings, developer, _fixture.Navigator, log, mayStart);
        page.NotifyShown();

        // Without a UI thread the read that showing started and the load's own read would run side by side.
        await model.ShownRead.WaitAsync(TimeSpan.FromSeconds(10), Token);
        await page.LoadAsync(Token);
        _fixture.Dispatcher.RunPending();
        _games.Dispatcher.RunPending();
        return page;
    }
}
