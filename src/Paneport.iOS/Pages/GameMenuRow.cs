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

    private readonly RowViewModel _row;
    private readonly ModelFollower _follower;
    private readonly UILabel _detail = Styles.Text(UIFontTextStyle.Footnote, UIColor.SecondaryLabel);
    private readonly UIView _control;

    public GameMenuRow(RowViewModel row)
    {
        _row = row;
        _follower = new ModelFollower(Draw);
        _control = row switch
        {
            SwitchRowViewModel model => SwitchFor(model),
            ChoiceRowViewModel model => new ChoiceView(model.Choices, model.Choose),
            ButtonRowViewModel model => ButtonFor(model),
            _ => throw new NotSupportedException(row.GetType().Name),
        };

        // The texts give way to the control.
        var name = Styles.Text(UIFontTextStyle.Body, UIColor.Label);
        name.Text = row.Name;
        foreach (var text in (UILabel[])[name, _detail])
        {
            text.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
            text.SetContentCompressionResistancePriority(1, UILayoutConstraintAxis.Horizontal);
        }

        AddArrangedSubview(new UIStackView([name, _detail]) { Axis = UILayoutConstraintAxis.Vertical });
        AddArrangedSubview(_control);
        Spacing = 12;
        HeightAnchor.ConstraintGreaterThanOrEqualTo(Least).Active = true;
        Arrange();
        _follower.Start(row);
    }

    // With the largest texts the control stands below the name.
    public void Arrange()
    {
        var largest = Styles.HasLargestTexts;
        Axis = largest ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal;
        Alignment = largest ? UIStackViewAlignment.Leading : UIStackViewAlignment.Center;
        Draw();
    }

    public void Leave() => _follower.Stop();

    private void Draw()
    {
        var detail = string.Empty;
        switch (_row, _control)
        {
            case (SwitchRowViewModel row, UISwitch control):
                control.SetState(row.IsOn, Window is not null);
                control.Enabled = row.CanChange;
                detail = row.Detail;
                break;
            case (ChoiceRowViewModel row, ChoiceView control):
                control.Show(row.Chosen);
                break;
            case (ButtonRowViewModel row, UIButton control):
                var configuration = control.Configuration!;
                configuration.Title = row.ButtonText;
                control.Configuration = configuration;
                control.AccessibilityLabel = $"{row.ButtonText}, {row.Name}";
                detail = row.Detail;
                break;
        }

        _detail.Text = detail;
        _detail.Hidden = detail.Length == 0;
    }

    private static UISwitch SwitchFor(SwitchRowViewModel row)
    {
        var control = new UISwitch { AccessibilityLabel = row.Name };
        control.ValueChanged += (sender, _) => row.Change(((UISwitch)sender!).On);
        return control;
    }

    private static UIButton ButtonFor(ButtonRowViewModel row)
    {
        var configuration = UIButtonConfiguration.GrayButtonConfiguration;
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Capsule;
        configuration.BaseForegroundColor = UIColor.Label;
        var button = UIButton.GetButton(
            configuration, UIAction.Create(string.Empty, null, null, _ => row.Command.Run()));
        button.HeightAnchor.ConstraintGreaterThanOrEqualTo(Smallest).Active = true;
        return button;
    }
}
