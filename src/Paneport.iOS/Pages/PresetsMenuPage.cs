// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The page of the menu in a game with the presets that can be chosen, each with its picture (native-pages.md section
// 26). A tap counts at once and the page stays, so that the player can compare them. What the player pastes with iOS's
// own button shows on a page of its own first.
internal sealed class PresetsMenuPage : UIStackView
{
    private const int InALine = 4;
    private const int InALineOfTheLargestTexts = 2;
    private const int Between = 8;
    private const int LeastHeight = 44;

    private readonly GameMenuViewModel _model;
    private readonly UIPasteControl _paste;
    private readonly UIButton _adjust;
    private readonly UIStackView _buttons;
    private readonly UIStackView _head;
    private readonly UIStackView _groups = Column(4);
    private readonly UILabel _note = GameMenuRow.SmallText();
    private Dictionary<RowViewModel, PresetMenuCard> _cards = [];
    private IReadOnlyList<RowGroup> _shown = [];
    private bool _isForTheLargest;

    public PresetsMenuPage(GameMenuViewModel model)
    {
        _model = model;
        Axis = UILayoutConstraintAxis.Vertical;
        Spacing = 4;
        PasteConfiguration = Pasting.Texts();
        _paste = Pasting.ButtonOverAGame(this, UIPasteControlDisplayMode.IconAndLabel);
        _paste.HeightAnchor.ConstraintGreaterThanOrEqualTo(LeastHeight).Active = true;
        _adjust = ControlsPanel.Words(model.AdjustThis, GameMenuRow.PaleButton());
        _buttons = new UIStackView(
            [_paste, _adjust, ControlsPanel.Words(model.Resume, ControlsPanel.WhiteButton())])
        {
            Spacing = Between,
        };
        _head = HeadOf(model.PresetsTitle, model.Back, _buttons);
        AddArrangedSubview(_head);
        AddArrangedSubview(_groups);
        AddArrangedSubview(_note);
        Arrange();
    }

    // What the walk looks at and works, because it cannot tap.
    public IReadOnlyCollection<PresetMenuCard> Cards => _cards.Values;

    public UIButton Adjust => _adjust;

    // The card of the preset that was pasted last, once it is there.
    public UIView? Added => _model.Added is { } added ? _cards.GetValueOrDefault(added) : null;

    // The way back with the title, and what can be done with the page.
    public static UIStackView HeadOf(string title, ShelfMenuItem back, UIView buttons)
    {
        var name = Styles.Text(UIFontTextStyle.Headline, UIColor.White);
        name.Text = title;
        name.AccessibilityTraits = UIAccessibilityTrait.Header;
        name.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
        var way = new UIStackView([ControlsPanel.Sign(back, "chevron.backward"), name])
        {
            Alignment = UIStackViewAlignment.Center,
            Spacing = Between,
        };
        return new UIStackView([way, buttons]) { Spacing = Between };
    }

    public override void Paste(NSItemProvider[] itemProviders) => Pasting.Read(itemProviders, _model.Paste);

    // With the largest texts the buttons stand below the title, and a line has room for two cards.
    public void Arrange()
    {
        var largest = Styles.HasLargestTexts;
        _head.Axis = largest ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal;
        _buttons.Axis = _head.Axis;
        foreach (var card in _cards.Values)
        {
            card.Arrange();
        }

        if (largest != _isForTheLargest)
        {
            _isForTheLargest = largest;
            ShowTheGroups();
        }
    }

    // Only while the page shows, because the pictures are drawn on the way.
    public void Draw()
    {
        if (!ReferenceEquals(_model.PresetGroups, _shown))
        {
            _shown = _model.PresetGroups;
            ShowTheGroups();
        }

        _adjust.Hidden = !_model.CanAdjust;
        _note.Text = _model.Note;
        _note.Hidden = _model.Note.Length == 0;
    }

    public void Leave()
    {
        foreach (var card in _cards.Values)
        {
            card.Leave();
        }
    }

    // A preset that stays keeps its card, and so its picture.
    private void ShowTheGroups()
    {
        var before = _cards;
        _cards = [];
        foreach (var view in _groups.ArrangedSubviews)
        {
            view.RemoveFromSuperview();
        }

        foreach (var group in _shown)
        {
            var name = GameMenuRow.SmallText();
            name.Text = group.Header;
            name.AccessibilityTraits = UIAccessibilityTrait.Header;
            _groups.AddArrangedSubview(name);
            foreach (var line in group.Rows.Chunk(_isForTheLargest ? InALineOfTheLargestTexts : InALine))
            {
                var view = LineOf([.. line.OfType<PresetRowViewModel>().Select(cardOf)]);
                _groups.AddArrangedSubview(view);
                _groups.SetCustomSpacing(Between, view);
            }

            if (group.Footer.Length > 0)
            {
                var note = GameMenuRow.SmallText();
                note.Text = group.Footer;
                _groups.AddArrangedSubview(note);
            }
        }

        foreach (var (row, card) in before)
        {
            if (!_cards.ContainsKey(row))
            {
                card.Leave();
            }
        }

        PresetMenuCard cardOf(PresetRowViewModel row)
        {
            if (!before.TryGetValue(row, out var card))
            {
                card = new PresetMenuCard(row);
                card.Arrange();
            }

            _cards[row] = card;
            return card;
        }
    }

    // A line that is not full has room at its end, so that every card is as wide as the others.
    private UIStackView LineOf(UIView[] cards)
    {
        var missing = (_isForTheLargest ? InALineOfTheLargestTexts : InALine) - cards.Length;
        return new UIStackView([.. cards, .. Enumerable.Range(0, missing).Select(_ => new UIView())])
        {
            Distribution = UIStackViewDistribution.FillEqually,
            Spacing = Between,
        };
    }

    private static UIStackView Column(int spacing) => new()
    {
        Axis = UILayoutConstraintAxis.Vertical,
        Spacing = spacing,
    };
}
