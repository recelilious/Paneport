// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A row of the menu in a game: its name with what there is to say below it, and its control at the end.
internal sealed class GameMenuRow : UIStackView
{
    private const int Least = 48;
    private const int Smallest = 44;
    private const int WidthOfAButton = 84;
    private const int WidestValue = 180;

    // A stack view asks each of its texts for an equal share of the width, a button's title too, with priority 759.
    // iOS's own red is too dark on the glass.
    public static readonly UIColor Red = UIColor.FromRGB(255, 105, 97);

    private const float MoreThanTheStack = 999;

    private readonly RowViewModel _row;
    private readonly ModelFollower _follower;
    private readonly UILabel _name = Styles.Text(UIFontTextStyle.Body, UIColor.Label);
    private readonly UILabel _detail = SmallText();
    private readonly UIView _control;
    private IReadOnlyList<IReadOnlyList<ShelfMenuItem>>? _menu;

    // The limit of a button whose title is cut, if the row has one.
    private readonly NSLayoutConstraint? _widest;

    public GameMenuRow(RowViewModel row, int least = Least)
    {
        _row = row;
        _follower = new ModelFollower(Draw);
        _control = row switch
        {
            SwitchRowViewModel model => SwitchFor(model),
            ChoiceRowViewModel model => new ChoiceView(model.Choices, model.Choose),
            ButtonRowViewModel model => ButtonFor(model),
            SettingRowViewModel => ButtonForAValue(),
            _ => throw new NotSupportedException(row.GetType().Name),
        };

        if (row is SettingRowViewModel or ButtonRowViewModel { OpensPage: true })
        {
            _widest = _control.WidthAnchor.ConstraintLessThanOrEqualTo(WidestValue);
        }

        _name.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
        _detail.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
        AddArrangedSubview(new UIStackView([_name, _detail]) { Axis = UILayoutConstraintAxis.Vertical });
        AddArrangedSubview(_control);

        // VoiceOver hears the name once: the control says it, all but a choice, whose segments do not.
        _name.IsAccessibilityElement = _control is ChoiceView;
        HeightAnchor.ConstraintGreaterThanOrEqualTo(least).Active = true;
        Arrange();
        _follower.Start(row);
    }

    // With the largest texts the control stands below the name, as wide as its title needs. Beside it, the texts give
    // way to the control.
    public void Arrange()
    {
        var largest = Styles.HasLargestTexts;
        Axis = largest ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal;
        Alignment = largest ? UIStackViewAlignment.Leading : UIStackViewAlignment.Center;
        Spacing = largest ? 4 : 12;
        var stays = largest ? (float)UILayoutPriority.DefaultHigh : 1;
        _name.SetContentCompressionResistancePriority(stays, UILayoutConstraintAxis.Horizontal);
        _detail.SetContentCompressionResistancePriority(stays, UILayoutConstraintAxis.Horizontal);
        if (_widest is { } widest)
        {
            widest.Active = !largest;
        }

        Draw();
    }

    public void Leave() => _follower.Stop();

    // iOS's own second color of texts is too faint on dark glass.
    public static UILabel SmallText() => Styles.Text(UIFontTextStyle.Footnote, UIColor.White.ColorWithAlpha(0.7f));

    // A button that can be seen on the glass, whatever the game shows behind it.
    public static UIButtonConfiguration PaleButton()
    {
        var configuration = UIButtonConfiguration.GrayButtonConfiguration;
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Capsule;
        configuration.BaseBackgroundColor = UIColor.White.ColorWithAlpha(0.16f);
        configuration.BaseForegroundColor = UIColor.White;
        return configuration;
    }

    private void Draw()
    {
        _name.Text = _row.Name;
        var detail = string.Empty;
        switch (_row, _control)
        {
            case (SwitchRowViewModel row, UISwitch control):
                control.SetState(row.IsOn, Window is not null);
                control.Enabled = row.CanChange;
                control.AccessibilityLabel = row.Name;
                detail = row.Detail;
                break;
            case (ChoiceRowViewModel row, ChoiceView control):
                control.Show(row.Chosen);
                break;
            case (ButtonRowViewModel row, UIButton control):
                var configuration = control.Configuration!;
                configuration.Title = row.ButtonText;
                control.Configuration = configuration;
                control.Enabled = row.IsEnabled;
                control.AccessibilityLabel = $"{row.ButtonText}, {row.Name}";
                detail = row.Detail;
                break;
            case (SettingRowViewModel row, UIButton control):
                var value = control.Configuration!;
                value.Title = row.Value;
                control.Configuration = value;
                control.AccessibilityLabel = row.Name;
                control.AccessibilityValue = row.SpokenValue;
                if (!ReferenceEquals(row.Menu, _menu))
                {
                    _menu = row.Menu;
                    control.Menu = MenuActions.Sections(_menu);
                }

                break;
        }

        _detail.Text = detail;
        _detail.Hidden = detail.Length == 0;
    }

    private static UISwitch SwitchFor(SwitchRowViewModel row)
    {
        var control = new UISwitch();
        control.ValueChanged += (sender, _) => row.Change(((UISwitch)sender!).On);
        return control;
    }

    // Its value, which opens the menu of what can be chosen.
    private static UIButton ButtonForAValue()
    {
        var configuration = PaleButton();
        configuration.Indicator = UIButtonConfigurationIndicator.Popup;
        configuration.TitleLineBreakMode = UILineBreakMode.TailTruncation;
        var button = UIButton.GetButton(configuration, null);
        button.ShowsMenuAsPrimaryAction = true;
        button.SetContentHuggingPriority(MoreThanTheStack, UILayoutConstraintAxis.Horizontal);
        button.HeightAnchor.ConstraintGreaterThanOrEqualTo(Smallest).Active = true;
        return button;
    }

    // One that opens a page says what is chosen there. A long name of the player's is cut, or it would push the name of
    // the row away.
    private static UIButton ButtonFor(ButtonRowViewModel row)
    {
        var configuration = PaleButton();
        if (row.OpensPage)
        {
            configuration.Image = UIImage.GetSystemImage("chevron.forward");
            configuration.PreferredSymbolConfigurationForImage =
                UIImageSymbolConfiguration.Create(UIImageSymbolScale.Small);
            configuration.ImagePlacement = NSDirectionalRectEdge.Trailing;
            configuration.ImagePadding = 6;
            configuration.TitleLineBreakMode = UILineBreakMode.TailTruncation;
        }

        var button = UIButton.GetButton(
            configuration, UIAction.Create(string.Empty, null, null, _ => row.Command.Run()));
        button.SetContentHuggingPriority(MoreThanTheStack, UILayoutConstraintAxis.Horizontal);
        button.WidthAnchor.ConstraintGreaterThanOrEqualTo(WidthOfAButton).Active = true;
        button.HeightAnchor.ConstraintGreaterThanOrEqualTo(Smallest).Active = true;
        return button;
    }
}
