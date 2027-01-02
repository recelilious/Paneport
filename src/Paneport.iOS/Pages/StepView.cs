// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// What a page over the sheet's list shows that says one thing and offers at most two: its content, which scrolls
// where it needs more room, and the buttons. These stand at the end of the sheet, where a thumb reaches them, or
// scroll with the content.
internal sealed class StepView : UIView
{
    private const int Gap = 12;

    private readonly UIScrollView _scroll = new() { TranslatesAutoresizingMaskIntoConstraints = false };
    private readonly UIStackView _column = PresetParts.Column([]);
    private readonly UIStackView _buttons = PresetParts.Column([]);
    private readonly UILabel _below =
        Styles.Text(UIFontTextStyle.Footnote, UIColor.SecondaryLabel, UITextAlignment.Center);

    // iOS's page for missing content, for a step that has only words.
    private readonly UIContentUnavailableView _words =
        MissingContent.ViewOf(UIContentUnavailableConfiguration.CreateEmptyConfiguration());

    // What holds while the buttons stand at the end of the sheet, and what holds the content there without them.
    private readonly NSLayoutConstraint[] _standing;
    private readonly NSLayoutConstraint _scrolling;

    private (string Title, string Detail, string? Symbol)? _said;
    private (ShelfMenuItem? Main, ShelfMenuItem? Second, bool GoesOn) _offered;

    public StepView()
    {
        BackgroundColor = UIColor.SystemGroupedBackground;
        _buttons.Spacing = 4;
        _words.TranslatesAutoresizingMaskIntoConstraints = false;
        _scroll.AddSubview(_column);
        AddSubview(_scroll);
        AddSubview(_words);
        AddSubview(_buttons);
        var content = _scroll.ContentLayoutGuide;
        var sides = ReadableContentGuide;

        // Without a button the stack would be as tall as it liked. The words take what the buttons leave, also while
        // they are hidden: with a height of their own they would take it from the content.
        var nothing = _buttons.HeightAnchor.ConstraintEqualTo(0);
        nothing.Priority = 100;
        _words.SetContentHuggingPriority(1, UILayoutConstraintAxis.Vertical);
        _words.SetContentCompressionResistancePriority(1, UILayoutConstraintAxis.Vertical);
        _scrolling = _scroll.BottomAnchor.ConstraintEqualTo(SafeAreaLayoutGuide.BottomAnchor);
        _standing =
        [
            _scroll.BottomAnchor.ConstraintEqualTo(_buttons.TopAnchor, -Gap),
            _words.BottomAnchor.ConstraintEqualTo(_buttons.TopAnchor, -Gap),
            _buttons.LeadingAnchor.ConstraintEqualTo(sides.LeadingAnchor),
            _buttons.TrailingAnchor.ConstraintEqualTo(sides.TrailingAnchor),
            _buttons.BottomAnchor.ConstraintEqualTo(SafeAreaLayoutGuide.BottomAnchor, -Gap),
        ];
        NSLayoutConstraint.ActivateConstraints(
        [
            _scroll.TopAnchor.ConstraintEqualTo(TopAnchor),
            _scroll.LeadingAnchor.ConstraintEqualTo(LeadingAnchor),
            _scroll.TrailingAnchor.ConstraintEqualTo(TrailingAnchor),
            content.WidthAnchor.ConstraintEqualTo(_scroll.FrameLayoutGuide.WidthAnchor),
            _column.TopAnchor.ConstraintEqualTo(content.TopAnchor, Gap),
            _column.BottomAnchor.ConstraintEqualTo(content.BottomAnchor, -Gap),
            _column.LeadingAnchor.ConstraintEqualTo(sides.LeadingAnchor),
            _column.TrailingAnchor.ConstraintEqualTo(sides.TrailingAnchor),
            _words.TopAnchor.ConstraintEqualTo(SafeAreaLayoutGuide.TopAnchor),
            _words.LeadingAnchor.ConstraintEqualTo(sides.LeadingAnchor),
            _words.TrailingAnchor.ConstraintEqualTo(sides.TrailingAnchor),
            nothing,
            .. _standing,
        ]);
    }

    // With the largest texts, or on a phone on its side, buttons that stand would leave a card too little room.
    public bool ButtonsScroll { get; set; }

    // A step with a card or texts of its own. A text without words takes no room.
    public void Show(UIView[] parts)
    {
        _words.Hidden = true;
        _scroll.Hidden = false;
        if (!ButtonsScroll)
        {
            Stand();
        }
        else if (!_scrolling.Active)
        {
            NSLayoutConstraint.DeactivateConstraints(_standing);
            _scrolling.Active = true;
        }

        UIView[] column = ButtonsScroll ? [.. parts, _buttons] : parts;
        if (!_column.ArrangedSubviews.SequenceEqual(column))
        {
            Replace(_column, column);
        }

        foreach (var text in parts.OfType<UILabel>())
        {
            text.Hidden = string.IsNullOrEmpty(text.Text);
        }
    }

    // A step that has only words. Without a symbol it waits for something.
    public void Show(string title, string detail, string? symbol)
    {
        _scroll.Hidden = true;
        _words.Hidden = false;
        Stand();
        if (_said == (title, detail, symbol))
        {
            return;
        }

        _said = (title, detail, symbol);
        if (symbol is not null)
        {
            _words.Configuration = MissingContent.Of(title, detail, symbol);
            return;
        }

        var waiting = UIContentUnavailableConfiguration.CreateLoadingConfiguration();
        waiting.Text = title;
        _words.Configuration = waiting;
    }

    // goesOn says whether the main button is what the player wants now: then it is filled. below stands under it.
    public void Offer(ShelfMenuItem? main, ShelfMenuItem? second, bool goesOn, string below = "")
    {
        _below.Text = below;
        _below.Hidden = below.Length == 0;
        if (_offered == (main, second, goesOn))
        {
            return;
        }

        _offered = (main, second, goesOn);
        List<UIView> buttons = [];
        if (main is not null)
        {
            buttons.Add(Button(main, goesOn ? WideButton.Filled(main.Text) : WideButton.Gray(main.Text)));
            buttons.Add(_below);
        }

        if (second is not null)
        {
            var plain = WideButton.Plain(second.Text);
            plain.BaseForegroundColor = second.IsDestructive ? UIColor.SystemRed : UIColor.Label;
            buttons.Add(Button(second, plain));
        }

        Replace(_buttons, buttons);
        _buttons.SetCustomSpacing(Gap, _below);
    }

    private void Stand()
    {
        if (_scrolling.Active)
        {
            _scrolling.Active = false;
            _buttons.RemoveFromSuperview();
            AddSubview(_buttons);
            NSLayoutConstraint.ActivateConstraints(_standing);
        }
    }

    private static UIButton Button(ShelfMenuItem item, UIButtonConfiguration look) =>
        UIButton.GetButton(look, MenuActions.For(item));

    private static void Replace(UIStackView stack, IEnumerable<UIView> views)
    {
        foreach (var old in stack.ArrangedSubviews)
        {
            old.RemoveFromSuperview();
        }

        foreach (var view in views)
        {
            stack.AddArrangedSubview(view);
        }
    }
}
