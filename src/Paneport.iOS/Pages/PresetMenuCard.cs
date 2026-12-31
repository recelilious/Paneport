// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.Controls;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A preset in the menu of a game: its picture, its name and whose it is, with a ring around the one in use, and the
// button for what else can be done with it in its lower right corner.
internal sealed class PresetMenuCard : UIView
{
    // On a narrower phone iOS makes the picture a little smaller. With the largest texts a line has two cards, so the
    // picture is larger, and has the words on its controls.
    private const int WidthOfThePicture = 140;
    private const int WidthWithTheLargestTexts = 300;
    private const int Edge = 8;
    private const int Corners = 18;

    // As large as a finger needs, with the sign itself at the end of the last line of the texts.
    private const int SideOfMore = 44;
    private const int WidthOfTheSign = 24;

    private readonly PresetRowViewModel _row;
    private readonly ModelFollower _follower;
    private readonly UIButton _button;
    private readonly UIButton _more = MoreButton();
    private readonly UIImageView _picture = new()
    {
        ClipsToBounds = true,
        ContentMode = UIViewContentMode.ScaleAspectFill,
    };

    private readonly UILabel _name =
        Styles.Label(Styles.Semibold(UIFontTextStyle.Subheadline, 15), UIColor.White);

    private readonly UILabel _detail = Styles.Label(
        Styles.Font(UIFontTextStyle.Caption1), UIColor.White.ColorWithAlpha(0.7f));

    private (ControlPreset? Preset, int Width) _drawn;

    public PresetMenuCard(PresetRowViewModel row)
    {
        _row = row;
        _button = UIButton.GetButton(
            GameMenuRow.PaleButton(), UIAction.Create(string.Empty, null, null, _ => row.Choose.Run()));
        _button.TranslatesAutoresizingMaskIntoConstraints = false;
        _picture.Layer.CornerRadius = Corners - Edge;
        _more.Hidden = row.Menu.Count == 0;
        _more.Menu = MenuActions.Sections(row.Menu);
        var beside = new UIView();
        var lower = new UIStackView([_detail, beside]);
        var all = new UIStackView([_picture, _name, lower])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            TranslatesAutoresizingMaskIntoConstraints = false,
            UserInteractionEnabled = false,
        };
        all.SetCustomSpacing(6, _picture);
        _button.AddSubview(all);
        AddSubviews(_button, _more);
        NSLayoutConstraint.ActivateConstraints(
        [
            _button.TopAnchor.ConstraintEqualTo(TopAnchor),
            _button.LeadingAnchor.ConstraintEqualTo(LeadingAnchor),
            _button.TrailingAnchor.ConstraintEqualTo(TrailingAnchor),
            _button.BottomAnchor.ConstraintEqualTo(BottomAnchor),
            _picture.HeightAnchor.ConstraintEqualTo(
                _picture.WidthAnchor, PresetSketch.HeightOf(WidthOfThePicture) / WidthOfThePicture),
            beside.WidthAnchor.ConstraintEqualTo(WidthOfTheSign),
            _more.WidthAnchor.ConstraintEqualTo(SideOfMore),
            _more.HeightAnchor.ConstraintEqualTo(SideOfMore),
            _more.TrailingAnchor.ConstraintEqualTo(TrailingAnchor),
            _more.BottomAnchor.ConstraintEqualTo(BottomAnchor),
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

    public UIButton More => _more;

    public UIImage? Picture => _picture.Image;

    // With the largest texts a name takes as many lines as it needs. Else a long one of the player's is cut.
    public void Arrange()
    {
        var lines = Styles.HasLargestTexts ? 0 : 1;
        _name.Lines = lines;
        _detail.Lines = lines;
        DrawThePicture();
    }

    public void Leave() => _follower.Stop();

    private void Draw()
    {
        _name.Text = _row.Name;
        var detail = _row.Said.Length > 0 ? _row.Said : _row.Detail;
        if (_row.Said.Length > 0 && _detail.Text != detail)
        {
            UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new NSString(detail));
        }

        _detail.Text = detail;
        DrawThePicture();
        var configuration = GameMenuRow.PaleButton();
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Fixed;
        var ground = configuration.Background;
        ground.CornerRadius = Corners;
        ground.StrokeColor = UIColor.White;
        ground.StrokeWidth = _row.IsChosen ? 2 : 0;
        configuration.Background = ground;
        _button.Configuration = configuration;
        _button.AccessibilityLabel = $"{_row.Name}, {detail}";
        _more.AccessibilityLabel = ControlPresetTexts.MoreOf(_row.Name);
        _button.AccessibilityTraits = _row.IsChosen
            ? UIAccessibilityTrait.Button | UIAccessibilityTrait.Selected
            : UIAccessibilityTrait.Button;
    }

    private void DrawThePicture()
    {
        var width = Styles.HasLargestTexts ? WidthWithTheLargestTexts : WidthOfThePicture;
        if (!ReferenceEquals(_row.Preset, _drawn.Preset) || width != _drawn.Width)
        {
            _drawn = (_row.Preset, width);
            _picture.Image = PresetSketch.Of(_row.Preset, width);
        }
    }

    private static UIButton MoreButton()
    {
        var configuration = UIButtonConfiguration.PlainButtonConfiguration;
        configuration.Image = UIImage.GetSystemImage("ellipsis");
        configuration.BaseForegroundColor = UIColor.White;
        configuration.ContentInsets = new NSDirectionalEdgeInsets(12, 8, 0, 0);
        var button = UIButton.GetButton(configuration, null);
        button.ShowsMenuAsPrimaryAction = true;
        button.TranslatesAutoresizingMaskIntoConstraints = false;
        return button;
    }
}
