// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The page of the menu in a game with what the player pasted (native-pages.md section 26): the preset with its
// picture and what its macros press, before anything of it is kept, or why the text holds none. It is made for one
// text, and only its buttons can change.
internal sealed class PastedPresetPage : UIStackView
{
    private const int WidthOfThePicture = 280;
    private const int Between = 8;

    private readonly UIStackView _head;
    private readonly UIStackView _buttons;
    private readonly ModelFollower _follower;

    public PastedPresetPage(GameMenuViewModel menu, PresetImportViewModel pasted)
    {
        Pasted = pasted;
        Axis = UILayoutConstraintAxis.Vertical;
        Spacing = Between;
        LayoutMarginsRelativeArrangement = true;
        DirectionalLayoutMargins = new NSDirectionalEdgeInsets(0, 0, Between, 0);
        _head = PresetsMenuPage.HeadOf(
            menu.PastedTitle, menu.Back, ControlsPanel.Words(menu.Resume, ControlsPanel.WhiteButton()));
        _buttons = new UIStackView
        {
            Distribution = UIStackViewDistribution.FillEqually,
            Spacing = Between,
        };
        AddArrangedSubview(_head);
        AddArrangedSubview(pasted.Preset is null ? Text(UIFontTextStyle.Body, pasted.Problem) : Found(pasted));
        Arrange();
        _follower = new ModelFollower(DrawTheButtons);
        _follower.Start(pasted);
    }

    public PresetImportViewModel Pasted { get; }

    public void Arrange()
    {
        _head.Axis = Styles.HasLargestTexts ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal;
        _buttons.Axis = _head.Axis;
    }

    public void Leave() => _follower.Stop();

    // A controller that comes or goes meanwhile changes whether the game can use the preset.
    private void DrawTheButtons()
    {
        foreach (var view in _buttons.ArrangedSubviews)
        {
            view.RemoveFromSuperview();
        }

        foreach (var button in ButtonsOf(Pasted))
        {
            _buttons.AddArrangedSubview(button);
        }
    }

    private UIStackView Found(PresetImportViewModel pasted)
    {
        var picture = PresetParts.PictureOf(pasted.Preset);
        picture.WidthAnchor.ConstraintEqualTo(WidthOfThePicture).Active = true;
        var about = GameMenuRow.SmallText();
        about.Text = pasted.About;
        var macros = GameMenuRow.SmallText();
        macros.Text = string.Join('\n', pasted.Macros);
        macros.Hidden = pasted.Macros.Count == 0;
        var texts = new UIStackView([Text(UIFontTextStyle.Headline, pasted.Name), about, macros, _buttons])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Spacing = 4,
        };
        texts.SetCustomSpacing(2 * Between, macros.Hidden ? about : macros);
        return new UIStackView([picture, texts])
        {
            Alignment = UIStackViewAlignment.Top,
            Spacing = 2 * Between,
        };
    }

    private static UIButton[] ButtonsOf(PresetImportViewModel pasted)
    {
        List<UIButton> buttons = [];
        if (pasted.Use is { } use)
        {
            buttons.Add(ControlsPanel.Words(use, ControlsPanel.WhiteButton()));
        }

        if (pasted.Keep is { } keep)
        {
            buttons.Add(ControlsPanel.Words(keep, GameMenuRow.PaleButton()));
        }

        return [.. buttons];
    }

    private static UILabel Text(UIFontTextStyle style, string text)
    {
        var label = Styles.Text(style, UIColor.White);
        label.Text = text;
        return label;
    }
}
