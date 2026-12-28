// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A row whose number goes up and down with iOS's stepper.
internal sealed class StepperCell : FollowingCell
{
    // What the stepper's handler reaches, as in TitleHeadCell.
    private readonly StrongBox<StepperRowViewModel?> _row = new();
    private UIStepper? _stepper;

    // UIKit makes the cells of a registered class.
    public StepperCell(NativeHandle handle)
        : base(handle)
    {
    }

    public void Show(StepperRowViewModel row)
    {
        _row.Value = row;
        Follow(row);
    }

    protected override void Render()
    {
        if (_row.Value is not { } row)
        {
            return;
        }

        var content = UIListContentConfiguration.ValueCellConfiguration;
        content.Text = row.Name;
        content.SecondaryText = row.Value;
        ContentConfiguration = content;
        _stepper ??= Build();
        _stepper.MinimumValue = row.Minimum;
        _stepper.MaximumValue = row.Maximum;
        _stepper.Value = row.Number;
        _stepper.Enabled = row.CanChange;
        _stepper.AccessibilityLabel = row.Name;
        _stepper.AccessibilityValue = row.Value;
    }

    private UIStepper Build()
    {
        var made = new UIStepper { StepValue = 1 };
        var shown = _row;
        made.ValueChanged += (sender, _) => shown.Value?.Change((int)((UIStepper)sender!).Value);
        made.SizeToFit();
        var accessory = new UICellAccessoryCustomView(made, UICellAccessoryPlacement.Trailing)
        {
            MaintainsFixedSize = Trial != 3,
        };
        if (Trial == 1)
        {
            accessory.ReservedLayoutWidth = made.Frame.Width;
        }
        else if (Trial == 2)
        {
            accessory.ReservedLayoutWidth = 0;
        }

        Accessories = [accessory];
        return made;
    }

    // For the branch test/native-shelf alone.
    public static int Trial { get; set; } = 1;
}
