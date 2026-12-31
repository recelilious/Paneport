// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// iOS's page for missing content below the row of the check program, which is no title of the player's
// (native-pages.md section 4). It belongs to the whole list and scrolls with it.
internal sealed class EmptyShelfView : UICollectionReusableView
{
    public const string Kind = "empty-shelf";
    public const string Symbol = "square.grid.2x2";

    // Enough for the page at iOS's usual size of the text. A taller page scrolls in its place.
    private const int Smallest = 340;

    private UIContentUnavailableView? _page;
    private NSLayoutConstraint? _height;

    // UIKit makes the views of a registered class.
    public EmptyShelfView(NativeHandle handle)
        : base(handle)
    {
    }

    public void Show(ShelfEmptyState empty)
    {
        _page?.RemoveFromSuperview();
        _page = MissingContent.ViewOf(MissingContent.Of(empty.Title, empty.Detail, Symbol, empty.Buttons));
        _page.TranslatesAutoresizingMaskIntoConstraints = false;
        AddSubview(_page);
        _height = _page.HeightAnchor.ConstraintGreaterThanOrEqualTo(Smallest);
        NSLayoutConstraint.ActivateConstraints(
        [
            _page.LeadingAnchor.ConstraintEqualTo(LeadingAnchor),
            _page.TrailingAnchor.ConstraintEqualTo(TrailingAnchor),
            _page.TopAnchor.ConstraintEqualTo(TopAnchor),
            _page.BottomAnchor.ConstraintEqualTo(BottomAnchor).Yielding(),
            _height,
        ]);
        Draw();
    }

    // Also when the text has another size.
    public void Draw()
    {
        if (_height is { } height)
        {
            height.Constant = UIFontMetrics.DefaultMetrics.GetScaledValue(Smallest, TraitCollection);
        }
    }
}
