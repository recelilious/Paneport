// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// What a page over the sheet's list shows that says one thing and offers at most two: its content, which scrolls
// where it needs more room, and the buttons at the end of the sheet, where a thumb reaches them.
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

        // Without a button the stack would be as tall as it liked.
        var nothing = _buttons.HeightAnchor.ConstraintEqualTo(0);
        nothing.Priority = 1;
        NSLayoutConstraint.ActivateConstraints(
        [
            _scroll.TopAnchor.ConstraintEqualTo(TopAnchor),
            _scroll.LeadingAnchor.ConstraintEqualTo(LeadingAnchor),
            _scroll.TrailingAnchor.ConstraintEqualTo(TrailingAnchor),
            _scroll.BottomAnchor.ConstraintEqualTo(_buttons.TopAnchor, -Gap),
            content.WidthAnchor.ConstraintEqualTo(_scroll.FrameLayoutGuide.WidthAnchor),
            _column.TopAnchor.ConstraintEqualTo(content.TopAnchor, Gap),
            _column.BottomAnchor.ConstraintEqualTo(content.BottomAnchor, -Gap),
            _column.LeadingAnchor.ConstraintEqualTo(sides.LeadingAnchor),
            _column.TrailingAnchor.ConstraintEqualTo(sides.TrailingAnchor),
            _words.TopAnchor.ConstraintEqualTo(SafeAreaLayoutGuide.TopAnchor),
            _words.LeadingAnchor.ConstraintEqualTo(sides.LeadingAnchor),
            _words.TrailingAnchor.ConstraintEqualTo(sides.TrailingAnchor),
            _words.BottomAnchor.ConstraintEqualTo(_buttons.TopAnchor, -Gap),
            _buttons.LeadingAnchor.ConstraintEqualTo(sides.LeadingAnchor),
            _buttons.TrailingAnchor.ConstraintEqualTo(sides.TrailingAnchor),
            _buttons.BottomAnchor.ConstraintEqualTo(SafeAreaLayoutGuide.BottomAnchor, -Gap),
            nothing,
        ]);
    }

    // A step with a card or texts of its own. A text without words takes no room.
    public void Show(UIView[] parts)
    {
        _words.Hidden = true;
        _scroll.Hidden = false;
        if (!_column.ArrangedSubviews.SequenceEqual(parts))
        {
            Replace(_column, parts);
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
