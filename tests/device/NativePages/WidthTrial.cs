// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// On the test branch alone: what makes a sheet narrow on a phone that is held sideways.
internal static class WidthTrial
{
    private static readonly CGSize s_whole = new(430, 300);
    private static readonly CGSize s_widthAlone = new(430, 0);

    public static async Task RunAsync(UIViewController below, Action<string> say)
    {
        if (below.PresentedViewController is not UINavigationController { TopViewController: { } page } pages)
        {
            say("seen: width: there is no sheet");
            return;
        }

        var sheet = pages.SheetPresentationController!;
        await MeasureAsync(pages, "as the app builds it", say);
        foreach (var (what, size) in ((string, CGSize)[])[("the page, a width alone", s_widthAlone), ("the page, both", s_whole)])
        {
            page.PreferredContentSize = size;
            sheet.AnimateChanges(sheet.InvalidateDetents);
            await MeasureAsync(pages, what, say);
        }

        foreach (var (what, size) in ((string, CGSize)[])[("the navigation, a width alone", s_widthAlone), ("the navigation, both", s_whole)])
        {
            pages.PreferredContentSize = size;
            sheet.AnimateChanges(sheet.InvalidateDetents);
            await MeasureAsync(pages, what, say);
        }

        sheet.AnimateChanges(() => sheet.WidthFollowsPreferredContentSizeWhenEdgeAttached = false);
        sheet.AnimateChanges(() => sheet.WidthFollowsPreferredContentSizeWhenEdgeAttached = true);
        await MeasureAsync(pages, "the switch off and on again", say);
        await below.DismissViewControllerAsync(false);
        foreach (var style in (UIModalPresentationStyle[])[UIModalPresentationStyle.PageSheet, UIModalPresentationStyle.FormSheet])
        {
            foreach (var size in (CGSize[])[s_widthAlone, s_whole])
            {
                var plain = new UIViewController { ModalPresentationStyle = style, PreferredContentSize = size };
                plain.View!.BackgroundColor = UIColor.Clear;
                var presentation = plain.SheetPresentationController!;
                presentation.Detents = [UISheetPresentationControllerDetent.Create("page", _ => 300)];
                presentation.PrefersEdgeAttachedInCompactHeight = true;
                presentation.WidthFollowsPreferredContentSizeWhenEdgeAttached = true;
                await below.PresentViewControllerAsync(plain, false);
                await MeasureAsync(plain, $"a plain page as {style} with {size.Width}x{size.Height}", say);
                await below.DismissViewControllerAsync(false);
            }
        }
    }

    private static async Task MeasureAsync(UIViewController sheet, string what, Action<string> say)
    {
        await Task.Delay(1000);
        var (view, window) = (sheet.View!, sheet.View!.Window!);
        var place = view.ConvertRectToView(view.Bounds, window);
        var wanted = sheet.PreferredContentSize;
        say($"seen: width: {what}: {place.Width:0}x{place.Height:0} at {place.X:0},{place.Y:0} in a window of "
            + $"{window.Bounds.Width:0}x{window.Bounds.Height:0}, and it asks for {wanted.Width:0}x{wanted.Height:0}");
    }
}
