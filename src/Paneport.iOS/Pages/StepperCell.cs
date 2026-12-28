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

        // For a stepper, unlike for a switch or a button, iOS reserves only the width of a small sign and puts the
        // middle of the control there. It then lies over the number and reaches out of the row.
        Accessories =
        [
            new UICellAccessoryCustomView(made, UICellAccessoryPlacement.Trailing)
            {
                MaintainsFixedSize = true,
                ReservedLayoutWidth = made.Frame.Width,
            },
        ];
        return made;
    }
}
