// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The row with the largest texts. Beside the button the name would have hardly any room, so the button stands below
// the name and the line, level with the cover, as in the downloads.
internal sealed class ShelfTallCell : ShelfListCell
{
    private UIListContentView? _head;
    private NSLayoutConstraint? _endsAtHead;
    private NSLayoutConstraint? _endsAtButton;

    // UIKit makes the cells of a registered class.
    public ShelfTallCell(NativeHandle handle)
        : base(handle)
    {
    }

    protected override UIView LayOut(ShelfRowViewModel row, UIListContentConfiguration content)
    {
        // The cell's own margins hold the row and its button, so the row has none.
        content.AxesPreservingSuperviewLayoutMargins = UIAxis.Neither;
        content.DirectionalLayoutMargins = NSDirectionalEdgeInsets.Zero;
        if (_head is null)
        {
            _head = Build(content);
        }

        _head.Configuration = content;
        RowButton.Hidden = !row.HasAction;
        if (row.HasAction)
        {
            DrawButton(row, UIControlContentHorizontalAlignment.Leading);
        }

        // The one that no longer holds goes first, so that the two never stand together.
        var (old, wanted) = row.HasAction ? (_endsAtHead!, _endsAtButton!) : (_endsAtButton!, _endsAtHead!);
        old.Active = false;
        wanted.Active = true;
        return _head;
    }

    private UIListContentView Build(UIListContentConfiguration content)
    {
        var head = new UIListContentView(content) { TranslatesAutoresizingMaskIntoConstraints = false };
        var button = RowButton;
        button.TranslatesAutoresizingMaskIntoConstraints = false;
        ContentView.AddSubview(head);
        ContentView.AddSubview(button);

        // Where the name and the line begin, after the cover.
        var indent = content.ImageProperties.ReservedLayoutSize.Width + content.ImageToTextPadding;
        var margins = ContentView.LayoutMarginsGuide;
        _endsAtHead = head.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor, -10).Yielding();
        _endsAtButton = button.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor, -10).Yielding();
        NSLayoutConstraint.ActivateConstraints(
        [
            head.LeadingAnchor.ConstraintEqualTo(margins.LeadingAnchor),
            head.TrailingAnchor.ConstraintEqualTo(margins.TrailingAnchor),
            head.TopAnchor.ConstraintEqualTo(ContentView.TopAnchor, 10),
            button.TopAnchor.ConstraintEqualTo(head.BottomAnchor, 8),
            button.LeadingAnchor.ConstraintEqualTo(head.LeadingAnchor),
            button.TrailingAnchor.ConstraintLessThanOrEqualTo(margins.TrailingAnchor),
            button.WidthAnchor.ConstraintGreaterThanOrEqualTo(44),
            button.HeightAnchor.ConstraintGreaterThanOrEqualTo(44).Yielding(),
            SeparatorLayoutGuide.LeadingAnchor.ConstraintEqualTo(margins.LeadingAnchor, indent),
        ]);
        return head;
    }
}
