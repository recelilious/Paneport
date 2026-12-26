// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using UIKit;

namespace Paneport.IOS.Pages;

// Fields on a card with a line between them, as a list has its rows.
internal sealed class FieldCard : UIStackView
{
    public FieldCard(params CardField[] fields)
    {
        Axis = UILayoutConstraintAxis.Vertical;
        this.MakeCard();
        foreach (var field in fields)
        {
            if (ArrangedSubviews.Length > 0)
            {
                AddArrangedSubview(new UIStackView([new ThinLine()])
                {
                    DirectionalLayoutMargins = new NSDirectionalEdgeInsets(0, CardField.Edge, 0, CardField.Edge),
                    LayoutMarginsRelativeArrangement = true,
                });
            }

            AddArrangedSubview(field);
        }
    }
}

// A field as wide as its card, so that a touch beside the text reaches it too.
internal sealed class CardField : UITextField
{
    public const int Edge = 16;

    public CardField() => HeightAnchor.ConstraintGreaterThanOrEqualTo(52).Active = true;

    public override CGRect TextRect(CGRect forBounds) => base.TextRect(forBounds).Inset(Edge, 0);

    public override CGRect EditingRect(CGRect forBounds) => base.EditingRect(forBounds).Inset(Edge, 0);

    public override CGRect PlaceholderRect(CGRect forBounds) => TextRect(forBounds);
}

// As thin as the screen can draw it.
internal sealed class ThinLine : UIView
{
    public ThinLine() => BackgroundColor = UIColor.Separator;

    public override CGSize IntrinsicContentSize =>
        new(NoIntrinsicMetric, 1 / nfloat.Max(1, TraitCollection.DisplayScale));
}
