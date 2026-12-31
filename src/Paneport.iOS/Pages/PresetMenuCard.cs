// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A preset in the menu of a game: its picture, its name and whose it is, with a ring around the one in use.
internal sealed class PresetMenuCard : UIView
{
    // On a narrower phone iOS makes the picture a little smaller.
    private const int WidthOfThePicture = 140;
    private const int Edge = 8;
    private const int Corners = 18;

    private readonly PresetRowViewModel _row;
    private readonly ModelFollower _follower;
    private readonly UIButton _button;
    private readonly UIImageView _picture = new()
    {
        ClipsToBounds = true,
        ContentMode = UIViewContentMode.ScaleAspectFill,
    };

    private readonly UILabel _name =
        Styles.Label(Styles.Semibold(UIFontTextStyle.Subheadline, 15), UIColor.White);

    private readonly UILabel _detail = Styles.Label(
        Styles.Font(UIFontTextStyle.Caption1), UIColor.White.ColorWithAlpha(0.7f));

    private ControlPreset? _drawn;

    public PresetMenuCard(PresetRowViewModel row)
    {
        _row = row;
        _button = UIButton.GetButton(
            GameMenuRow.PaleButton(), UIAction.Create(string.Empty, null, null, _ => row.Choose.Run()));
        _button.TranslatesAutoresizingMaskIntoConstraints = false;
        _picture.Layer.CornerRadius = Corners - Edge;
        var all = new UIStackView([_picture, _name, _detail])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            TranslatesAutoresizingMaskIntoConstraints = false,
            UserInteractionEnabled = false,
        };
        all.SetCustomSpacing(6, _picture);
        _button.AddSubview(all);
        AddSubview(_button);
        NSLayoutConstraint.ActivateConstraints(
        [
            _button.TopAnchor.ConstraintEqualTo(TopAnchor),
            _button.LeadingAnchor.ConstraintEqualTo(LeadingAnchor),
            _button.TrailingAnchor.ConstraintEqualTo(TrailingAnchor),
            _button.BottomAnchor.ConstraintEqualTo(BottomAnchor),
            _picture.HeightAnchor.ConstraintEqualTo(
                _picture.WidthAnchor, PresetSketch.HeightOf(WidthOfThePicture) / WidthOfThePicture),
            all.TopAnchor.ConstraintEqualTo(_button.TopAnchor, Edge),
            all.LeadingAnchor.ConstraintEqualTo(_button.LeadingAnchor, Edge),
            all.TrailingAnchor.ConstraintEqualTo(_button.TrailingAnchor, -Edge),
            all.BottomAnchor.ConstraintEqualTo(_button.BottomAnchor, -Edge),
        ]);
        _follower = new ModelFollower(Draw);
        _follower.Start(row);
    }

    // What the walk looks at and works, because it cannot tap.
    public PresetRowViewModel Row => _row;

    public UIButton Button => _button;

    public UIImage? Picture => _picture.Image;

    // With the largest texts a name takes as many lines as it needs. Else a long one of the player's is cut.
    public void Arrange()
    {
        var lines = Styles.HasLargestTexts ? 0 : 1;
        _name.Lines = lines;
        _detail.Lines = lines;
    }

    public void Leave() => _follower.Stop();

    private void Draw()
    {
        _name.Text = _row.Name;
        _detail.Text = _row.Detail;
        if (!ReferenceEquals(_row.Preset, _drawn))
        {
            _drawn = _row.Preset;
            _picture.Image = PresetSketch.Of(_row.Preset, WidthOfThePicture);
        }

        var configuration = GameMenuRow.PaleButton();
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Fixed;
        var ground = configuration.Background;
        ground.CornerRadius = Corners;
        ground.StrokeColor = UIColor.White;
        ground.StrokeWidth = _row.IsChosen ? 2 : 0;
        configuration.Background = ground;
        _button.Configuration = configuration;
        _button.AccessibilityLabel = $"{_row.Name}, {_row.Detail}";
        _button.AccessibilityTraits = _row.IsChosen
            ? UIAccessibilityTrait.Button | UIAccessibilityTrait.Selected
            : UIAccessibilityTrait.Button;
    }
}
