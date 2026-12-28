// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.Core.Heat;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// For the branch test/native-shelf alone: where UIKit puts the controls of the rows, and what it makes of their widths.
internal sealed partial class NativePageWalk
{
    private async Task MeasureAsync()
    {
        foreach (var made in (UIView[])[new UIStepper(), new UISwitch()])
        {
            say($"trial: new {Sizes(made)}");
            made.SizeToFit();
            using var accessory = new UICellAccessoryCustomView(made, UICellAccessoryPlacement.Trailing)
            {
                MaintainsFixedSize = true,
            };
            say($"trial: sized {Sizes(made)}; reserved {accessory.ReservedLayoutWidth}, "
                + $"the standard is {UICellAccessory.StandardDimension}");
        }

        MeasureTheRow("the button of the shelf", ListOf(Page()!.View!)!.VisibleCells[0], AllIn<UIButton>);
        TapTab(FrameTabKind.Settings);
        await UntilAsync(() => PagesDiffer(1), "trial: the settings");
        await Task.Delay(700);
        Tap(Group("programs").Rows[0]);
        await UntilAsync(() => PagesDiffer(2) ?? MenusDiffer(), "trial: the defaults");
        await Task.Delay(700);
        for (var trial = 0; trial < 4; trial++)
        {
            StepperCell.Trial = trial;
            Tap(Group("picture").Rows[2]);
            await UntilAsync(() => PagesDiffer(3), "trial: the frame rate by heat");
            await Task.Delay(700);
            Curve().Choose(HeatPreset.Custom);
            await Task.Delay(1000);
            var cool = Group("curve").Rows.OfType<StepperRowViewModel>().First();
            MeasureTheRow($"way {trial}, the row came later", CellOf(cool), AllIn<UIStepper>);
            Navigation().PopViewController(true);
            await UntilAsync(() => PagesDiffer(2), "trial: back");
            await Task.Delay(700);
            Tap(Group("picture").Rows[2]);
            await UntilAsync(() => PagesDiffer(3), "trial: the frame rate by heat again");
            await Task.Delay(1000);
            cool = Group("curve").Rows.OfType<StepperRowViewModel>().First();
            var cell = CellOf(cool);
            MeasureTheRow($"way {trial}, the row was there", cell, AllIn<UIStepper>);
            cell.SetNeedsLayout();
            cell.LayoutIfNeeded();
            MeasureTheRow($"way {trial}, laid out again", cell, AllIn<UIStepper>);
            if (trial == 0)
            {
                using var other = new UISwitch();
                other.SizeToFit();
                ((UICollectionViewListCell)cell).Accessories =
                [
                    new UICellAccessoryCustomView(other, UICellAccessoryPlacement.Trailing)
                    {
                        MaintainsFixedSize = true,
                    },
                ];
                await Task.Delay(500);
                MeasureTheRow("a switch in that row", cell, AllIn<UISwitch>);
            }

            Curve().Choose(HeatPreset.Balanced);
            await Task.Delay(700);
            Navigation().PopViewController(true);
            await UntilAsync(() => PagesDiffer(2), "trial: back again");
            await Task.Delay(700);
        }

        StepperCell.Trial = 1;
        Navigation().PopViewController(true);
        await UntilAsync(() => PagesDiffer(1), "trial: the settings again");
        TapTab(FrameTabKind.Library);
        await UntilAsync(() => PagesDiffer(1), "trial: the shelf again");
        await Task.Delay(700);
    }

    private static string Sizes(UIView view) => $"{view.GetType().Name} frame {view.Frame}, "
        + $"fits {view.SizeThatFits(new CGSize(0, 0))}, own {view.IntrinsicContentSize}, "
        + $"insets {view.AlignmentRectInsets}";

    private void MeasureTheRow<T>(string when, UICollectionViewCell cell, Func<UIView, IEnumerable<T>> find)
        where T : UIView
    {
        CGRect placeOf(UIView view) => view.ConvertRectToView(view.Bounds, cell);
        foreach (var control in find(cell))
        {
            var holder = control.Superview!;
            say($"trial: {when}: {Sizes(control)}, in the row {placeOf(control)}, "
                + $"in a {holder.GetType().Name} at {placeOf(holder)}");
        }

        var accessories = (cell as UICollectionViewListCell)?.Accessories.OfType<UICellAccessoryCustomView>() ?? [];
        say($"trial: {when}: the row {cell.Bounds}, its content {cell.ContentView.Frame}, its margins "
            + $"{cell.LayoutMargins}, reserved {string.Join(" ", accessories.Select(one => one.ReservedLayoutWidth))}, "
            + $"texts {string.Join(" ", LabelsIn(cell).Select(label => $"{label.Text} {placeOf(label)}"))}");
    }
}
