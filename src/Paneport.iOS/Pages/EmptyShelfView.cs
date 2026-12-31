// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// What an empty shelf says below the row of the check program, which is no title of the player's (native-pages.md
// section 4). It belongs to the whole list and scrolls with it.
internal sealed class EmptyShelfView : UICollectionReusableView
{
    public const string Kind = "empty-shelf";
    public const string Symbol = "square.grid.2x2";

    // Enough for iOS's page at its usual size of the text. A taller page scrolls in its place.
    private const int Smallest = 340;

    private ShelfEmptyState? _empty;
    private UIView? _page;

    // Of iOS's page, or null while the page is a low one.
    private NSLayoutConstraint? _height;

    // UIKit makes the views of a registered class.
    public EmptyShelfView(NativeHandle handle)
        : base(handle)
    {
        RegisterForTraitChanges(
            [typeof(UITraitVerticalSizeClass)],
            static (environment, _) => (environment as EmptyShelfView)?.Turn());
    }

    public void Show(ShelfEmptyState empty)
    {
        _empty = empty;
        _page?.RemoveFromSuperview();
        var isLow = TraitCollection.VerticalSizeClass == UIUserInterfaceSizeClass.Compact;
        _page = isLow
            ? LowPageOf(empty)
            : MissingContent.ViewOf(MissingContent.Of(empty.Title, empty.Detail, Symbol, empty.Buttons));
        _page.TranslatesAutoresizingMaskIntoConstraints = false;
        AddSubview(_page);

        // The words of a low page stand level with those of the row, 16 points inside the card.
        PreservesSuperviewLayoutMargins = isLow;
        var (leading, trailing) = isLow
            ? (LayoutMarginsGuide.LeadingAnchor, LayoutMarginsGuide.TrailingAnchor)
            : (LeadingAnchor, TrailingAnchor);
        NSLayoutConstraint.ActivateConstraints(
        [
            _page.LeadingAnchor.ConstraintEqualTo(leading, isLow ? 16 : 0),
            _page.TrailingAnchor.ConstraintEqualTo(trailing, isLow ? -16 : 0),
            _page.TopAnchor.ConstraintEqualTo(TopAnchor, isLow ? 8 : 0),
            _page.BottomAnchor.ConstraintEqualTo(BottomAnchor, isLow ? -20 : 0).Yielding(),
        ]);
        _height = isLow ? null : _page.HeightAnchor.ConstraintGreaterThanOrEqualTo(Smallest);
        if (_height is not null)
        {
            _height.Active = true;
        }

        Draw();
    }

    // Also when the text has another size.
    public void Draw()
    {
        if (_height is { } height)
        {
            height.Constant = UIFontMetrics.DefaultMetrics.GetScaledValue(Smallest, TraitCollection);
        }
        else if (_page is UIStackView { ArrangedSubviews: [_, UIStackView buttons] } page)
        {
            // The largest texts leave no room beside each other.
            var isLarge = Styles.HasLargestTexts;
            page.Axis = buttons.Axis =
                isLarge ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal;
            page.Alignment = isLarge ? UIStackViewAlignment.Fill : UIStackViewAlignment.Center;
        }
    }

    // The phone was turned, and the list has to ask how tall the page is now.
    private void Turn()
    {
        if (_empty is { } empty)
        {
            Show(empty);
            (Superview as UICollectionView)?.CollectionViewLayout.InvalidateLayout();
        }
    }

    // On a phone that is held sideways little fits below the row, and iOS's page would have its button outside the
    // screen. The words and the buttons stand beside each other there, without the picture.
    private static UIStackView LowPageOf(ShelfEmptyState empty)
    {
        var title = Styles.Label(Styles.Bold(UIFontTextStyle.Title2), UIColor.Label);
        title.Lines = 0;
        title.Text = empty.Title;
        var detail = Styles.Text(UIFontTextStyle.Subheadline, UIColor.SecondaryLabel);
        detail.Text = empty.Detail;
        detail.Hidden = empty.Detail.Length == 0;
        var texts = new UIStackView([title, detail]) { Axis = UILayoutConstraintAxis.Vertical, Spacing = 4 };

        // The main one stands at the edge, below the button of the row. Below the largest texts each fills the width,
        // which a required width of its own would not let it do.
        var buttons = new UIStackView(
            [.. empty.Buttons.Select((item, at) => WideButton.For(item, isMain: at == 0)).Reverse()])
        {
            Spacing = 8,
        };
        foreach (var button in buttons.ArrangedSubviews)
        {
            button.SetContentHuggingPriority(999, UILayoutConstraintAxis.Horizontal);
            button.SetContentCompressionResistancePriority(999, UILayoutConstraintAxis.Horizontal);
        }

        return new UIStackView([texts, buttons]) { Spacing = 16 };
    }
}
