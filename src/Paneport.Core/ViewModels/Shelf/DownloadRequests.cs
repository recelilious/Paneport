// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Steam;

namespace Paneport.Core.ViewModels.Shelf;

// What a tap on Download, Update, Resume or Try again does where Steam is not there for it, the same on every page
// (docs/design/native-pages.md section 11). A sign-in that is kept connects by itself; only a player without one is
// asked to sign in, right where they are. Everything runs on the UI thread. "connectAgain" never fails.
internal sealed class DownloadRequests(
    AppServices services, IUiDispatcher dispatcher, Func<INavigator> navigator, Func<Task> connectAgain)
{
    private readonly HashSet<uint> _waiting = [];

    // Raised when a title begins or ends to wait for Steam.
    public event EventHandler? Changed;

    public bool IsWaiting(uint appId) => _waiting.Contains(appId);

    // Asks the library, and once more when Steam is there. The answer is null when the player has to sign in first:
    // "again" then does the whole request anew after the sign-in, and never fails.
    public async Task<InstallAnswer?> AskAsync(uint appId, Func<Task<InstallAnswer>> ask, Func<Task> again)
    {
        // The player may be on another tab when it turns out that they have to sign in.
        var stack = navigator();
        var answer = await ask();
        if (answer is { IsAccepted: false, Needs: SteamNeed.Connection })
        {
            await WaitingAsync(
                appId,
                async () =>
                {
                    // It joins a connection that is on its way. Whatever comes of it, the library says what is missing.
                    _ = await services.Steam.ResumeAsync(CancellationToken.None);
                    answer = await ask();
                });
        }

        if (answer.Needs == SteamNeed.SignIn)
        {
            await SignInAsync(stack, appId, again);
            return null;
        }

        if (answer is { IsAccepted: true, Needs: SteamNeed.Connection } && services.Steam.Status.HasGivenUp)
        {
            // The download waits in the queue, and nothing else connects again while the app is open.
            _ = connectAgain();
        }

        return answer;
    }

    // Opens the sign-in where the player tapped, which leads back there. It says what comes after it.
    private Task SignInAsync(INavigator stack, uint appId, Func<Task> again)
    {
        // Two downloads can wait together and both miss the sign-in. The player makes it once.
        if (stack is PageStack { Top: SignInViewModel })
        {
            return Task.CompletedTask;
        }

        var (note, goesOn) = AfterTheSignIn(appId);
        return stack.PushAsync(
            new SignInViewModel(
                services.Steam,
                dispatcher,
                stack,
                services.Log,
                note,
                goesOn ? () => _ = WaitingAsync(appId, again) : null),
            CancellationToken.None);
    }

    // A download goes on by itself only where its size is known, which the sign-in then says: the phone may be on a
    // mobile connection. Without the size the player taps once more.
    private (string Note, bool GoesOn) AfterTheSignIn(uint appId)
    {
        var state = services.SteamLibrary!.Library.State;
        var title = state.Titles.FirstOrDefault(title => title.AppId == appId);
        var download = state.Downloads.FirstOrDefault(download => download.AppId == appId);
        var name = title?.Name ?? download?.Name;
        name = string.IsNullOrWhiteSpace(name) ? LibraryTexts.SteamApp(appId) : name;
        var isUpdate = download?.IsUpdate ?? (title is not null && ShelfRowViewModel.IsOnDevice(title));
        var bytes = download is not null ? download.TotalBytes - download.WrittenBytes : isUpdate ? null : title?.Size;
        return bytes is { } left
            ? (isUpdate
                ? SignInTexts.ThenUpdates(name, LibraryText.Size(Math.Max(0, left)))
                : SignInTexts.ThenDownloads(name, LibraryText.Size(Math.Max(0, left))), true)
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
}
