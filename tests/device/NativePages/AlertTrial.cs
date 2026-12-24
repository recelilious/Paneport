// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// On the branch test/native-shelf only: from which controller, and when, iOS takes an alert while the search is active.
internal sealed class AlertTrial(FrameViewModel frame, FrameController controller, Action<string> say)
{
    private UIViewController _page = controller;
    private UISearchController _search = null!;

    public async Task RunAsync()
    {
        await frame.SelectAsync(FrameTabKind.Search);
        await Task.Delay(1500);
        _page = ((UINavigationController)controller.SelectedTab!.ViewController!).TopViewController!;
        _search = _page.NavigationItem.SearchController!;
        await TryAsync("A page, search closed", () => _page);

        await OpenAsync(1500);
        await TryAsync("B topmost, search open", () => Presenting.Topmost(_page));
        await TryAsync("C topmost, search open, again", () => Presenting.Topmost(_page));
        await TryAsync("D frame, search open", () => controller);
        await CloseAsync(1500);

        await OpenAsync(100);
        await TryAsync("E topmost, search opening", () => Presenting.Topmost(_page));
        await CloseAsync(1500);

        await OpenAsync(100);
        await TryAsync("F frame, search opening", () => controller);
        await CloseAsync(100);
        await TryAsync("G topmost, search closing", () => Presenting.Topmost(_page));
        await Task.Delay(1500);

        _search.Active = true;
        await TryAsync("H topmost, in the same turn", () => Presenting.Topmost(_page));
        await CloseAsync(1500);
        say("trial end");
        throw new InvalidOperationException("The trial has ended.");
    }

    private async Task OpenAsync(int wait)
    {
        _search.Active = true;
        await Task.Delay(wait);
        State("opened");
    }

    private async Task CloseAsync(int wait)
    {
        _search.Active = false;
        await Task.Delay(wait);
        State("closed");
    }

    private void State(string what) => say(
        $"  {what}: active={_search.Active} chain={Chain()} searchWindow={_search.ViewIfLoaded?.Window is not null}"
        + $" coming={_search.IsBeingPresented} going={_search.IsBeingDismissed}"
        + $" presentedBy={Name(_search.PresentingViewController)}"
        + $" coordinators: search={_search.GetTransitionCoordinator() is not null}"
        + $" page={_page.GetTransitionCoordinator() is not null} frame={controller.GetTransitionCoordinator() is not null}");

    private async Task TryAsync(string what, Func<UIViewController> host)
    {
        var from = host();
        State(what + " before");
        var alert = UIAlertController.Create("Trial", what, UIAlertControllerStyle.Alert);
        alert.AddAction(UIAlertAction.Create("OK", UIAlertActionStyle.Default, null));
        from.PresentViewController(alert, true, null);
        var at0 = Name(alert.PresentingViewController);
        await Task.Delay(100);
        var at100 = Name(alert.PresentingViewController);
        await Task.Delay(1000);
        var shows = alert.ViewIfLoaded?.Window is not null;
        say($"{what}: from={Name(from)} by at once={at0} by after 100 ms={at100} shows={shows} chain={Chain()}");
        if (alert.PresentingViewController is not null)
        {
            await alert.DismissViewControllerAsync(true);
            State("alert closed");
        }
    }

    private string Chain()
    {
        var names = new List<string>();
        var at = _page.PresentedViewController;
        while (at is not null && names.Count < 5)
        {
            names.Add(Name(at));
            at = at.PresentedViewController;
        }

        return names.Count > 0 ? string.Join(">", names) : "none";
    }

    private static string Name(UIViewController? controller) => controller?.GetType().Name ?? "nobody";
}
