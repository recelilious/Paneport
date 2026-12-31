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

    public void SignedIn()
    {
        Steam.SignInState = SteamSignInState.SignedIn;
        Steam.Status = new SteamSessionStatus(SteamSessionState.LoggedOn, SignInSaved: true, SteamTransport.None, Problem: null);
    }

    public LibraryViewModel NewLibraryPage() => new(
        Fakes.Library, Navigator, Fakes.Log, steamLibrary: Services, steamService: Steam);

    // Shows the page the way the shell does, then loads it, and runs what the dispatcher queued. The app
    // reads a title's entries at both steps on its one UI thread. Without one the two reads would run side
    // by side here, and the older could have the last word, so the first ends before the second begins.
    public async Task<T> ShowAsync<T>(T page)
        where T : PageViewModel
    {
        page.NotifyShown();
        if (page is SteamTitleDetailsViewModel title)
        {
            await title.ShownRead.WaitAsync(TimeSpan.FromSeconds(10));
        }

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
