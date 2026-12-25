// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using CoreGraphics;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// On the test branch alone: what iOS does with an alert that is asked for while something else comes or goes.
internal sealed partial class NativePageWalk
{
    private async Task TryAlertsAsync()
    {
        foreach (var way in (string[])["a sheet comes", "a sheet goes", "a sheet goes right after", "a menu is open"])
        {
            using var sheet = new UIViewController { ModalPresentationStyle = UIModalPresentationStyle.PageSheet };
            using var button = new UIButton(new CGRect(100, 200, 100, 44));
            if (way == "a menu is open")
            {
                button.Menu = UIMenu.Create([UIAction.Create("Made up", null, null, _ => { })]);
                button.ShowsMenuAsPrimaryAction = true;
                controller.View!.AddSubview(button);
                await Task.Delay(300);
                button.PerformPrimaryAction();
                await Task.Delay(1000);
            }
            else
            {
                controller.PresentViewController(sheet, true, null);
                await Task.Delay(way == "a sheet comes" ? 50 : 1500);
                if (way == "a sheet goes")
                {
                    controller.DismissViewController(true, null);
                    await Task.Delay(50);
                }
            }

            var top = Presenting.Topmost(controller);
            var over = top == controller ? "the frame" : top == sheet ? "the sheet" : top.Class.Name;
            using var alert = UIAlertController.Create("Made up", "Made up.", UIAlertControllerStyle.Alert);
            var came = -1L;
            var clock = Stopwatch.StartNew();
            top.PresentViewController(alert, true, () => came = clock.ElapsedMilliseconds);
            var taken = alert.PresentingViewController is not null ? "taken at once" : "not taken at once";
            if (way == "a sheet goes right after")
            {
                controller.DismissViewController(true, null);
            }

            await Task.Delay(2500);
            var there = alert.PresentingViewController is not null ? "there" : "not there";
            var said = came < 0 ? "never said to be shown" : $"said to be shown after {came} ms";
            say($"trial: {way}: asked of {over}, {taken}, {said}, {there} after 2.5 s");
            if (way == "a menu is open")
            {
                button.ContextMenuInteraction?.DismissMenu();
                await Task.Delay(1000);
                there = alert.PresentingViewController is not null ? "there" : "not there";
                say($"trial: the menu went: the alert is {there}");
                button.RemoveFromSuperview();
            }

            for (var attempt = 0; attempt < 5 && controller.PresentedViewController is not null; attempt++)
            {
                controller.DismissViewController(false, null);
                await Task.Delay(500);
            }
        }
    }
}
