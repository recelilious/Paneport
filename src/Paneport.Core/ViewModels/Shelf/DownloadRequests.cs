// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Steam;

namespace Paneport.Core.ViewModels.Shelf;

// What a tap on Download, Update, Resume or Try again does where Steam is not there for it, the same on every page
// (docs/design/native-pages.md section 11). A sign-in that is kept connects by itself; only a player without one is
// asked to sign in, right where they are. Everything runs on the UI thread. "refuseElsewhere" says a refusal to a
// player who has left the page of the tap.
internal sealed class DownloadRequests(
    AppServices services, IUiDispatcher dispatcher, Func<INavigator> navigator, Action<uint, InstallAnswer> refuseElsewhere)
{
    private readonly HashSet<uint> _waiting = [];

    // Raised when a title begins or ends to wait for Steam.
    public event EventHandler? Changed;

    public bool IsWaiting(uint appId) => _waiting.Contains(appId);

    // Asks the library, and once more when Steam is there. "refuse" says why not on the page of the tap. It never
    // fails.
    public Task AskAsync(uint appId, Func<Task<InstallAnswer>> ask, Action<InstallAnswer> refuse)
    {
        var stack = navigator();
        return AskAsync(new Tap(appId, ask, refuse, stack, (stack as PageStack)?.Top));
    }

    private async Task AskAsync(Tap tap)
    {
        var wasKept = services.Steam.Status.SignInSaved == true;
        var answer = await AskOnceAsync(tap);
        if (answer is { IsAccepted: false, Needs: SteamNeed.Connection })
        {
            await WaitingAsync(
                tap.AppId,
                async () =>
                {
                    await ConnectAsync();
                    answer = await AskOnceAsync(tap);
                });

            // The player signed out meanwhile, which also ends what they asked for before. A sign-in that Steam
            // refused leaves its problem behind.
            if (answer.Needs == SteamNeed.SignIn && wasKept && services.Steam.Status.Problem is null)
            {
                return;
            }
        }

        if (answer.Needs == SteamNeed.SignIn)
        {
            await SignInAsync(tap);
        }
        else if (!answer.IsAccepted)
        {
            if (tap.IsPageLeft)
            {
                refuseElsewhere(tap.AppId, answer);
            }
            else
            {
                tap.Refuse(answer);
            }
        }
        else if (answer.Needs == SteamNeed.Connection && services.Steam.Status.IsAtRest)
        {
            // The download waits in the queue, and nothing else may connect again while the app is open.
            _ = ConnectAsync();
        }
    }

    private async Task<InstallAnswer> AskOnceAsync(Tap tap)
    {
        try
        {
            return await tap.Ask();
        }
        catch (Exception exception)
        {
            Log("A request", exception);
            return InstallAnswer.Refused(SteamTitleTexts.DidNotWork);
        }
    }

    // Joins a connection that is on its way, or starts one. Whatever comes of it, the library says what is missing.
    private async Task ConnectAsync()
    {
        try
        {
            _ = await services.Steam.ResumeAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            Log("Connecting", exception);
        }
    }

    private void Log(string what, Exception exception) => services.Log.Write(
        LogLevel.Warning, nameof(DownloadRequests), $"{what} failed with {exception.GetType().Name}.");

    // Opens the sign-in where the player tapped, which leads back there. It says what comes after it.
    private Task SignInAsync(Tap tap)
    {
        // Two downloads can wait together and both miss the sign-in. The player makes it once.
        if (tap.Stack is PageStack { Top: SignInViewModel })
        {
            return Task.CompletedTask;
        }

        var (note, goesOn) = AfterTheSignIn(tap.AppId);
        return tap.Stack.PushAsync(
            new SignInViewModel(
                services.Steam,
                dispatcher,
                tap.Stack,
                services.Log,
                note,
                goesOn ? () => _ = WaitingAsync(tap.AppId, () => AskAsync(tap)) : null),
            CancellationToken.None);
    }

    // A download goes on by itself only where its size is known, which the sign-in then says: the phone may be on a
    // mobile connection. Without the size the player taps once more, unless it waits in the queue already.
    private (string Note, bool GoesOn) AfterTheSignIn(uint appId)
    {
        var state = services.SteamLibrary!.Library.State;
        var title = state.Titles.FirstOrDefault(title => title.AppId == appId);
        var download = state.Downloads.FirstOrDefault(download => download.AppId == appId);
        var name = title?.Name ?? download?.Name;
        name = string.IsNullOrWhiteSpace(name) ? LibraryTexts.SteamApp(appId) : name;
        var isUpdate = download?.IsUpdate ?? (title is not null && ShelfRowViewModel.IsOnDevice(title));
        if ((download?.TotalBytes - download?.WrittenBytes ?? (isUpdate ? null : title?.Size)) is { } left)
        {
            var size = LibraryText.Size(Math.Max(0, left));
            return (isUpdate ? SignInTexts.ThenUpdates(name, size) : SignInTexts.ThenDownloads(name, size), true);
        }

        return download is { Status: InstallStatus.Queued or InstallStatus.Downloading }
            ? (isUpdate ? SignInTexts.ThenUpdates(name) : SignInTexts.ThenDownloads(name), true)
            : (isUpdate ? SignInTexts.ToUpdate(name) : SignInTexts.ToDownload(name), false);
    }

    private async Task WaitingAsync(uint appId, Func<Task> work)
    {
        // What goes on after a sign-in may have to wait for the connection once more.
        var begins = _waiting.Add(appId);
        if (begins)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        try
        {
            await work();
        }
        finally
        {
            if (begins)
            {
                _waiting.Remove(appId);
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    // What the player asked for, and where.
    private sealed record Tap(
        uint AppId, Func<Task<InstallAnswer>> Ask, Action<InstallAnswer> Refuse, INavigator Stack, PageViewModel? Page)
    {
        public bool IsPageLeft => Page is not null && Stack is PageStack stack && !stack.Pages.Contains(Page);
    }
}
