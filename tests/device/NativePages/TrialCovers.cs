// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Only on test/native-shelf: the steps of AskForACoverTooEarlyAsync with the class of pull request 281.
internal sealed partial class NativePageWalk
{
    private async Task TryTheOldCoverAsync()
    {
        object? wanted = new();
        var cover = new OldFrameCover<object>(() => wanted, _ => FullCover.Of(new UIViewController()));
        var below = new ComingController(itself =>
        {
            say($"trial: it has appeared, with {Of(itself)}");
            cover.Show(itself, isBack: true);
        });
        controller.PresentViewController(below, true, null);
        await UntilAsync(
            () => below is { IsBeingPresented: true, ViewIfLoaded.Window: not null } ? null : "it does not come",
            "trial: a controller that comes");
        cover.Show(below);
        say($"trial: right after the request there is {Of(below)}");
        await UntilAsync(
            () => below.PresentedViewController is { IsBeingPresented: false } ? null : "it does not show", "trial: the cover");
        await Task.Delay(1500);
        wanted = null;
        cover.Show(below);
        await Task.Delay(4000);
        say($"trial: with the class of 281, 4 s after it was not wanted any more, there is {Of(below)}");
        controller.DismissViewController(true, null);
        await UntilAsync(() => controller.PresentedViewController is null ? null : "it still shows", "trial: the frame");
    }

    private static string Of(UIViewController below) => below.PresentedViewController is null ? "no cover" : "a cover";
}
