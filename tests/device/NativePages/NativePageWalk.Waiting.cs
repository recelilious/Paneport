// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The walk's part on downloads that wait in the queue while the session or the Wi-Fi is not there
// (docs/design/native-pages.md section 11). Each says what it lacks, and where only the player can bring that, its
// button does.
internal sealed partial class NativePageWalk
{
    private async Task BringWhatTheDownloadsLackAsync()
    {
        var all = steam.State;
        TapTab(FrameTabKind.Downloads);
        await WaitForWifiAsync(all);
        await ConnectOnceMoreAsync(all);
        await SignInFromTheQueueAsync(all);
        await SignInFromThePageAsync(all);

        TapTab(FrameTabKind.Library);
        Lack(DownloadWait.SignIn, all);
        var running = all.Downloads[0].AppId;
        await UntilAsync(
            () => TabDiffers(FrameTabKind.Library, strip: true)
                ?? (RowOf(running)?.Action == ShelfAction.SignIn ? ShelfDiffers() : "the row offers no sign-in"),
            "The shelf while its downloads wait for a sign-in");
        steam.Requests.Clear();
        TapButton(ShelfAction.SignIn, all.Downloads[0].Name);
        await SignInAsync(pages: 2, NoteFor(running));
        steam.Publish(all);
        await UntilAsync(
            () => PagesDiffer(1) ?? AskedTwiceDiffers($"resume {running}") ?? StripDiffers(true)
                ?? (RowOf(running)?.Action == ShelfAction.ShowDownload ? ShelfDiffers() : "the row still asks"),
            "The shelf once its downloads go on");
    }

    // What ran stands among the next ones, and the group says when they go on and where the switch is.
    private async Task WaitForWifiAsync(SteamLibraryState all)
    {
        Lack(DownloadWait.Wifi, all);
        await UntilAsync(
            () => GroupOf(DownloadGroupKind.Next) is var next
                && (next.Rows.Count != 3 || next.Footer != DownloadTexts.WaitsBecauseOfTheSwitch)
                    ? $"{next.Rows.Count} rows stand over \"{next.Footer}\""
                    : DownloadsDiffer(groups: 3),
            "The downloads that wait for Wi-Fi");
        Lack(DownloadWait.None, all);
        await UntilAsync(() => WaitsDiffer(DownloadWait.None), "The downloads once there is Wi-Fi");
    }

    // While the app connects, the rows say so and ask for nothing. Once it has given up, a tap has it try again.
    private async Task ConnectOnceMoreAsync(SteamLibraryState all)
    {
        foreach (var wait in (DownloadWait[])[DownloadWait.Connection, DownloadWait.NewTry])
        {
            Lack(wait, all);
            await UntilAsync(() => WaitsDiffer(wait), $"The downloads that wait for {wait}");
        }

        steam.Requests.Clear();
        var (row, button) = ButtonOf(DownloadGroupKind.Next);
        button.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        await UntilAsync(
            () => Session.Status.State != SteamSessionState.Connecting ? $"the session is {Session.Status.State}"
                : !steam.Requests.SequenceEqual([$"resume {row.AppId}"]) ? "the library was asked otherwise"
                : PagesDiffer(1),
            "The new try to connect");
        Lack(DownloadWait.None, all);
        await UntilAsync(() => WaitsDiffer(DownloadWait.None), "The downloads once the app is connected");
    }

    private async Task SignInFromTheQueueAsync(SteamLibraryState all)
    {
        Lack(DownloadWait.SignIn, all);
        await UntilAsync(() => WaitsDiffer(DownloadWait.SignIn), "The downloads that wait for a sign-in");
        steam.Requests.Clear();
        var (row, button) = ButtonOf(DownloadGroupKind.Next);
        button.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        await SignInAsync(pages: 2, NoteFor(row.AppId));
        steam.Publish(all);
        await UntilAsync(
            () => PagesDiffer(1) ?? AskedTwiceDiffers($"resume {row.AppId}") ?? WaitsDiffer(DownloadWait.None),
            "The downloads that go on after the sign-in");
    }

    // The same from the title's page, which a tap on the row opens over the downloads.
    private async Task SignInFromThePageAsync(SteamLibraryState all)
    {
        Lack(DownloadWait.SignIn, all);
        steam.Requests.Clear();
        var place = Downloads().Groups.ToList().IndexOf(GroupOf(DownloadGroupKind.Next));
        var row = GroupOf(DownloadGroupKind.Next).Rows[0];
        var list = ScrollTheListTo(place, 0);
        list.Delegate!.ItemSelected(list, NSIndexPath.FromRowSection(0, place));
        await UntilAsync(
            () => OfferDiffers(TitleAction.SignIn, DownloadTexts.SignInToGoOn),
            "The page of a title whose download waits for a sign-in");
        Start();
        await SignInAsync(pages: 3, NoteFor(row.AppId));
        steam.Publish(all);
        await UntilAsync(
            () => AskedTwiceDiffers($"resume {row.AppId}")
                ?? (TitlePage().Action == TitleAction.ShowDownload ? TitleDiffers() : "the page still asks"),
            "The page of a title whose download goes on");
        Navigation().PopViewController(true);
        await UntilAsync(
            () => PagesDiffer(1) ?? WaitsDiffer(DownloadWait.None), "The downloads after the title's page");
    }

    // What runs and waits lacks this and says so, and the session is as that needs it. With nothing lacking all go on.
    private void Lack(DownloadWait wait, SteamLibraryState all)
    {
        Session.Say(SampleSteamService.Lacking(wait));
        steam.Publish(SampleTitles.Lacking(all, wait));
    }

    private string? WaitsDiffer(DownloadWait wait)
    {
        ShelfAction[] offers = wait switch
        {
            DownloadWait.Connection => [ShelfAction.Pause, ShelfAction.None],
            DownloadWait.NewTry => [ShelfAction.Retry, ShelfAction.Retry],
            DownloadWait.SignIn => [ShelfAction.SignIn, ShelfAction.SignIn],
            _ => [ShelfAction.Pause, ShelfAction.None],
        };
        DownloadItemViewModel[] rows =
            [GroupOf(DownloadGroupKind.Running).Rows[0], GroupOf(DownloadGroupKind.Next).Rows[0]];
        return rows.FirstOrDefault(row => wait != DownloadWait.None && row.Line != DownloadTexts.WaitingFor(wait))
            is { } other
            ? $"{other.Name} says {other.Line}"
            : !rows.Select(row => row.Action).SequenceEqual(offers) ? "the rows offer something else"
            : DownloadsDiffer(groups: 4);
    }

    // What the sign-in says for a download with so much left.
    private string NoteFor(uint appId)
    {
        var download = steam.State.Downloads.First(download => download.AppId == appId);
        return SignInTexts.ThenDownloads(
            download.Name, LibraryText.Size(download.TotalBytes!.Value - download.WrittenBytes));
    }
}
