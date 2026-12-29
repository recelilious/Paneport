// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A row with a few choices on iOS's segments, as wide as the row.
internal sealed class ChoiceCell : FollowingCell
{
    private ChoiceRowViewModel? _row;
    private ChoiceRowViewModel? _built;
    private ChoiceView? _choices;

    // UIKit makes the cells of a registered class.
    public ChoiceCell(NativeHandle handle)
        : base(handle)
    {
    }

    public void Show(ChoiceRowViewModel row)
    {
        _row = row;
        Follow(row);
    }

    protected override void Render()
    {
        if (_row is not { } row)
        {
            return;
        }

        if (!ReferenceEquals(row, _built))
        {
            _built = row;
            Build(row);
        }

        _choices!.Show(row.Chosen);
    }

    private void Build(ChoiceRowViewModel row)
    {
        _choices?.RemoveFromSuperview();
        _choices = new ChoiceView(row.Choices, row.Choose) { TranslatesAutoresizingMaskIntoConstraints = false };
        ContentView.AddSubview(_choices);
        var margins = ContentView.LayoutMarginsGuide;
        NSLayoutConstraint.ActivateConstraints(
        [
            _choices.LeadingAnchor.ConstraintEqualTo(margins.LeadingAnchor),
            _choices.TrailingAnchor.ConstraintEqualTo(margins.TrailingAnchor),
            _choices.TopAnchor.ConstraintEqualTo(ContentView.TopAnchor, 10),
            _choices.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor, -10).Yielding(),
        ]);
    }
}
