// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using CoreFoundation;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Only on test/native-shelf: what iOS does with a cover that is asked for while the controller below it comes, and
// what the class of pull request 281 made of it.
internal sealed partial class NativePageWalk
{
    private async Task TryTheCoversAsync()
    {
        object? wanted = new();
        var cover = new OldFrameCover<object>(() => wanted, _ => FullCover.Of(new UIViewController()));
        var below = new UIViewController { ModalPresentationStyle = UIModalPresentationStyle.OverFullScreen };
        controller.PresentViewController(below, true, null);
        await UntilAsync(
            () => below is { IsBeingPresented: true, ViewIfLoaded.Window: not null } ? null : "it does not come",
            "trial: a controller that comes");
        cover.Show(below);
        var clock = Stopwatch.StartNew();
        say($"trial: right after the request there is {Of(below)}");
        await UntilAsync(() => below.IsBeingPresented ? "it still comes" : null, "trial: the controller");
        say($"trial: the controller had come after {clock.ElapsedMilliseconds} ms, with {Of(below)}");
        cover.Show(below, isBack: true);
        await UntilAsync(
            () => below.PresentedViewController is { IsBeingPresented: false } ? null : "it does not show",
            "trial: the cover");
        say($"trial: the cover had come after {clock.ElapsedMilliseconds} ms");
        wanted = null;
        cover.Show(below);
        await Task.Delay(4000);
        say($"trial: with the class of 281, 4 s after it was not wanted any more, there is {Of(below)}");
        controller.DismissViewController(true, null);
        await UntilAsync(() => controller.PresentedViewController is null ? null : "it still shows", "trial: the frame");

        foreach (var pages in (bool[])[false, true])
        {
            UIViewController watched = pages ? new WatchedTabs(say) : new Watched(say);
            controller.PresentViewController(watched, false, null);
            await Task.Delay(3000);
            say($"trial: 3 s later there is {Of(watched)}");
            controller.DismissViewController(false, null);
            await UntilAsync(() => controller.PresentedViewController is null ? null : "it still shows", "trial: the frame again");
        }
    }

    private static string Of(UIViewController below) => below.PresentedViewController is null ? "no cover" : "a cover";

    // Comes without animation, as the app's frame does, and asks for a cover in the first turn of the main queue in
    // which it lies in the window and has not appeared.
    private sealed class Watch(UIViewController self, string name, Action<string> say)
    {
        private readonly UIViewController _cover = FullCover.Of(new UIViewController());
        private bool _appeared;
        private int _turns;
        private int _inWindow;
        private string _asked = "none was asked for";

        public void Next() => DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            if (_appeared)
            {
                return;
            }

            _turns++;
            if (self.ViewIfLoaded?.Window is not null && ++_inWindow == 1)
            {
                var comes = self.IsBeingPresented;
                self.PresentViewController(_cover, true, null);
                _asked = $"one was asked for (it says that it comes: {comes}), and {(_cover.PresentingViewController is null ? "had no presenter" : "had one")} at once";
            }

            Next();
        });

        public void Appeared()
        {
            _appeared = true;
            say($"trial: {name} without animation: {_turns} turns before it had appeared, {_inWindow} of them in the window; "
                + $"{_asked}; now it has {(_cover.PresentingViewController is null ? "none" : "one")}, comes: {self.IsBeingPresented}");
        }
    }

    private sealed class Watched : UIViewController
    {
        private readonly Watch _watch;

        public Watched(Action<string> say)
        {
            _watch = new Watch(this, "a controller", say);
            ModalPresentationStyle = UIModalPresentationStyle.OverFullScreen;
        }

        public override void ViewWillAppear(bool animated)
        {
            base.ViewWillAppear(animated);
            _watch.Next();
        }

        public override void ViewDidAppear(bool animated)
        {
            base.ViewDidAppear(animated);
            _watch.Appeared();
        }
    }

    private sealed class WatchedTabs : UITabBarController
    {
        private readonly Watch _watch;

        public WatchedTabs(Action<string> say)
        {
            _watch = new Watch(this, "a controller with tabs", say);
            ModalPresentationStyle = UIModalPresentationStyle.OverFullScreen;
            Tabs = [.. Enumerable.Range(0, 4).Select(number => new UITab($"{number}", null, $"{number}", _ => new UIViewController()))];
        }

        public override void ViewWillAppear(bool animated)
        {
            base.ViewWillAppear(animated);
            _watch?.Next();
        }

        public override void ViewDidAppear(bool animated)
        {
            base.ViewDidAppear(animated);
            _watch?.Appeared();
        }
    }
}
