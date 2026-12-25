// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using CoreGraphics;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// On the test branch alone: what iOS does with an alert or a sheet that is asked for while something else comes or
// goes.
internal sealed partial class NativePageWalk
{
    private async Task TryAlertsAsync()
    {
        await TryTheWatchAsync();
        foreach (var way in (string[])["a sheet comes", "a sheet goes", "a sheet goes right after"])
        {
            using var sheet = new UIViewController { ModalPresentationStyle = UIModalPresentationStyle.PageSheet };
            controller.PresentViewController(sheet, true, null);
            await Task.Delay(way == "a sheet comes" ? 50 : 1500);
            if (way == "a sheet goes")
            {
                controller.DismissViewController(true, null);
                await Task.Delay(50);
            }

            using var alert = UIAlertController.Create("Made up", "Made up.", UIAlertControllerStyle.Alert);
            await AskAsync(way, alert, () =>
            {
                if (way == "a sheet goes right after")
                {
                    controller.DismissViewController(true, null);
                }
            });
            await ClearAsync();
        }

        foreach (var (way, wait) in ((string, int)[])[("a menu is open", -1), ("a menu goes", 0), ("a menu goes", 100)])
        {
            foreach (var isSheet in (bool[])[false, true])
            {
                using var button = new UIButton(new CGRect(100, 200, 100, 44))
                {
                    Menu = UIMenu.Create([UIAction.Create("Made up", null, null, _ => { })]),
                    ShowsMenuAsPrimaryAction = true,
                };
                controller.View!.AddSubview(button);
                await Task.Delay(300);
                button.PerformPrimaryAction();
                await Task.Delay(1000);
                if (wait >= 0)
                {
                    button.ContextMenuInteraction?.DismissMenu();
                    if (wait > 0)
                    {
                        await Task.Delay(wait);
                    }
                }

                using var asked = isSheet
                    ? new UIViewController { ModalPresentationStyle = UIModalPresentationStyle.PageSheet }
                    : UIAlertController.Create("Made up", "Made up.", UIAlertControllerStyle.Alert);
                var name = $"{(isSheet ? "sheet" : "alert")} while {way}{(wait > 0 ? $" since {wait} ms" : string.Empty)}";
                await AskAsync(name, asked, () => { });
                if (wait < 0)
                {
                    button.ContextMenuInteraction?.DismissMenu();
                    await Task.Delay(1000);
                    say($"trial: the menu went: it is {There(asked)}");
                }

                await ClearAsync();
                button.RemoveFromSuperview();
            }
        }
    }

    // Presenting.Show itself: the sheet that it asks goes at once, and it has to say that the alert was left out.
    private async Task TryTheWatchAsync()
    {
        using var sheet = new UIViewController { ModalPresentationStyle = UIModalPresentationStyle.PageSheet };
        controller.PresentViewController(sheet, true, null);
        await Task.Delay(1500);
        using var alert = UIAlertController.Create("Made up", "Made up.", UIAlertControllerStyle.Alert);
        var said = "nothing";
        var clock = Stopwatch.StartNew();
        Presenting.Show(
            alert,
            controller,
            () => said = $"shown after {clock.ElapsedMilliseconds} ms",
            () => said += $", left out after {clock.ElapsedMilliseconds} ms");
        controller.DismissViewController(true, null);
        await Task.Delay(4000);
        say($"trial: Presenting.Show said: {said}; it is {There(alert)}");
        await ClearAsync();
    }

    private async Task AskAsync(string way, UIViewController asked, Action rightAfter)
    {
        var chain = new List<string>();
        for (UIViewController? at = controller; at is not null; at = at.PresentedViewController)
        {
            chain.Add($"{at.Class.Name}{(at.IsBeingPresented ? " coming" : at.IsBeingDismissed ? " going" : string.Empty)}");
        }

        var came = -1L;
        var clock = Stopwatch.StartNew();
        Presenting.Topmost(controller).PresentViewController(asked, true, () => came = clock.ElapsedMilliseconds);
        var taken = asked.PresentingViewController is null ? "not taken at once" : "taken at once";
        rightAfter();
        await Task.Delay(2500);
        var said = came < 0 ? "never said to be shown" : $"said to be shown after {came} ms";
        say($"trial: {way}: over {string.Join(" > ", chain)}: {taken}, {said}, {There(asked)} after 2.5 s");
    }

    private static string There(UIViewController asked) =>
        asked.PresentingViewController is null ? "not there"
        : asked.ViewIfLoaded?.Window is null ? "there without a window"
        : "there";

    private async Task ClearAsync()
    {
        for (var attempt = 0; attempt < 5 && controller.PresentedViewController is not null; attempt++)
        {
            controller.DismissViewController(false, null);
            await Task.Delay(500);
        }

        await Task.Delay(300);
    }
}
