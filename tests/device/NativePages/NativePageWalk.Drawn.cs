// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.iOS;
using Avalonia.VisualTree;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The walk's part on the pages that Avalonia draws inside the frame (docs/design/native-pages.md section 15). The
// app has one of Avalonia's views already, over the game's, so that of a page is a second one.
internal sealed partial class NativePageWalk
{
    private const int Rounds = 10;
    private const int FirstRounds = 3;

    // A view that is not given back holds two or three pictures of the screen, of about 12 MB each.
    private const int MostMegabytes = 60;

    // Less than any keyboard takes.
    private const int KeyboardHeight = 150;

    private async Task OpenDrawnPagesAsync()
    {
        TapTab(FrameTabKind.Settings);
        await UntilAsync(() => TabDiffers(FrameTabKind.Settings, strip: false), "The settings before the drawn pages");
        using var behind = new OverlayView { Content = new TextBlock { Text = "Made up." } };
        var window = controller.View!.Window!;
        behind.Frame = window.Bounds;
        window.InsertSubview(behind, 0);

        await OpenAsync(Diagnostics(), "A page that Avalonia draws");
        await GoBackAsync("The settings after the drawn page");
        await TypeOnADrawnPageAsync();
        await OpenAndLeaveAsync();

        behind.RemoveFromSuperview();
        TapTab(FrameTabKind.Library);
        await UntilAsync(
            () => TabDiffers(FrameTabKind.Library, strip: true) ?? ShelfDiffers(), "The shelf after the drawn pages");
    }

    // The keyboard comes for a text field, the page makes room for it, and it goes with the page.
    private async Task TypeOnADrawnPageAsync()
    {
        // The frame stays on the screen, and its guide is made before the keyboard comes, so it follows it both ways.
        var keyboard = controller.View!.KeyboardLayoutGuide;
        await OpenAsync(SteamGate(), "A drawn page with a text field");
        if (Drawn() is not { } drawn)
        {
            return;
        }

        var page = Page()!.View!;
        var height = drawn.Frame.Height;
        ((Control)drawn.Content!).GetVisualDescendants().OfType<TextBox>().First().Focus();
        await UntilAsync(
            () => drawn.Frame.Height < height - KeyboardHeight
                ? null
                : $"it is {drawn.Frame.Height} high and was {height}, "
                    + $"and the keyboard begins at {page.KeyboardLayoutGuide.LayoutFrame.Top} of {page.Bounds.Height}",
            "The page above the keyboard");
        await GoBackAsync("The settings without the keyboard");
        await UntilAsync(
            () => keyboard.LayoutFrame.Height > KeyboardHeight ? "the keyboard is still there" : null,
            "The keyboard after the drawn page");
    }

    // A page that goes gives its memory back.
    private async Task OpenAndLeaveAsync()
    {
        var views = new List<WeakReference>();
        long first = 0;
        for (var round = 1; round <= Rounds; round++)
        {
            await OpenAsync(Diagnostics(), $"The drawn page, time {round}");
            views.Add(new WeakReference(Drawn()));
            await GoBackAsync($"The settings, time {round}");
            if (round == FirstRounds)
            {
                first = await MegabytesAsync();
            }
        }

        var last = await MegabytesAsync();
        var left = views.Count(view => view.IsAlive);
        say($"memory: {first} MB after {FirstRounds} times and {last} MB after {Rounds}; {left} views are left");
        await UntilAsync(
            () => last - first > MostMegabytes ? $"it went from {first} MB to {last} MB" : null,
            "The memory after the drawn pages");
    }

    private async Task<long> MegabytesAsync()
    {
        await Task.Delay(500);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        return (long)(services.Host.GetMemoryBudget().FootprintBytes / (1024 * 1024));
    }

    private DiagnosticsViewModel Diagnostics() => new(services.Host, services.Diagnostics, services.Log);

    // The developer's pages are the ones that Avalonia goes on drawing, and this one asks for an account.
    private SteamGateViewModel SteamGate() => new(
        services.Steam,
        new SampleGateSteps(),
        "Made up.",
        services.Diagnostics.Build,
        services.Diagnostics.Device,
        memory: null,
        new PersonalDataRedactor([]),
        services.SteamLibrary!.Dispatcher,
        services.Log);

    private async Task OpenAsync(PageViewModel page, string what)
    {
        _ = frame.SelectedPages.PushAsync(page, CancellationToken.None);
        await UntilAsync(() => PagesDiffer(2) ?? DrawnPageDiffers(page), what);
    }

    private async Task GoBackAsync(string what)
    {
        Navigation().PopViewController(true);
        await UntilAsync(() => RowsDiffer(pages: 1), what);
    }

    private AvaloniaView? Drawn() => Page()?.View!.Subviews.OfType<AvaloniaView>().SingleOrDefault();

    // The page fills what the bars leave free, and says something.
    private string? DrawnPageDiffers(PageViewModel page)
    {
        if (Page() is not HostedPageController { View: { } view } || Drawn() is not { Content: Control content } drawn)
        {
            return "Avalonia draws no page";
        }

        var (free, taken) = (view.SafeAreaLayoutGuide.LayoutFrame, drawn.Frame);
        if (Math.Abs(free.Top - taken.Top) > 1 || Math.Abs(free.Bottom - taken.Bottom) > 1
            || Math.Abs(free.Left - taken.Left) > 1 || Math.Abs(free.Right - taken.Right) > 1)
        {
            return $"the page is at {taken} and not at {free}";
        }

        if (!ReferenceEquals(content.DataContext, page))
        {
            return "the page of another view model shows";
        }

        if (page.IsLoading || page.LoadError is not null)
        {
            return page.LoadError ?? "the page still loads";
        }

        // The page's own view: where no template fits, the name of the type stands there as a text.
        var shown = content.FindControl<ContentControl>("Page")?.GetVisualDescendants().OfType<UserControl>()
            .FirstOrDefault(found => ReferenceEquals(found.DataContext, page));
        return shown is null ? "the page's own view is not there"
            : shown.GetVisualDescendants().OfType<TextBlock>().Any(text => text is
            { IsEffectivelyVisible: true, Text.Length: > 0, Bounds.Height: > 0 })
                ? null
                : "the page has no text";
    }
}
