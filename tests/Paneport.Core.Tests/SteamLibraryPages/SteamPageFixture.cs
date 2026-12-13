// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;

namespace Paneport.Core.Tests.SteamLibraryPages;

// The fakes that the Steam pages run over, and made-up titles whose IDs lie far above any that Steam
// has assigned. Not a test.
internal sealed class SteamPageFixture
{
    public const uint FirstId = 4_100_000_100;

    public SteamPageFixture()
    {
        Services = new SteamLibraryServices(Library, Dispatcher, null, Time);
    }

    public FakeServices Fakes { get; } = new();

    public FakeSteamLibrary Library { get; } = new();

    public FakeSteamService Steam { get; } = new();

    public FakeUiDispatcher Dispatcher { get; } = new();

    public FakeTimeProvider Time { get; } = new();

    public FakeNavigator Navigator { get; } = new();

    public SteamLibraryServices Services { get; }

    public static SteamTitle Owned(uint id, string name, string type = "game", long? size = null) =>
        new(id, name, type, InstallState.NotInstalled) { IsOwned = true, Size = size };

    public static SteamTitle Installed(uint id, string name, long size = 5_000_000_000) =>
        new(id, name, "game", InstallState.Installed) { IsOwned = true, IsInstalled = true, Size = size };

    public static SteamTitle WithState(SteamTitle title, InstallState state) => title with { Install = state };

    public static SteamDownload Download(uint id, string name, InstallStatus status, double progress = 0.5) =>
        new(id, name, status)
        {
            WrittenBytes = (long)(8_100_000_000 * progress),
            TotalBytes = 8_100_000_000,
            BytesPerSecond = status == InstallStatus.Downloading ? 12_400_000 : 0,
        };

    public static SteamLibraryState State(IEnumerable<SteamTitle> titles, params SteamDownload[] downloads) =>
        new([.. titles], downloads) { SyncedAt = new DateTimeOffset(2026, 11, 15, 11, 55, 0, TimeSpan.Zero) };

    public void SignedIn()
    {
        Steam.SignInState = SteamSignInState.SignedIn;
        Steam.Status = new SteamSessionStatus(SteamSessionState.LoggedOn, SignInSaved: true, SteamTransport.None, Problem: null);
    }

    public LibraryViewModel NewLibraryPage() => new(
        Fakes.Library, Navigator, Fakes.Log, steamLibrary: Services, steamService: Steam);

    // Shows the page the way the shell does, then loads it, and runs what the dispatcher queued.
    public async Task<T> ShowAsync<T>(T page)
        where T : PageViewModel
    {
        page.NotifyShown();
        await page.LoadAsync(CancellationToken.None);
        Dispatcher.RunPending();
        return page;
    }

    public void Publish(SteamLibraryState state)
    {
        Library.Publish(state);
        Dispatcher.RunPending();
    }
}
