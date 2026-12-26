// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The line about the last run, on a card above the shelf's groups (native-pages.md section 22).
internal sealed class LastRunView : UICollectionReusableView
{
    public const string Kind = "last-run";

    private const int Smallest = 44;

    // As for the cells: the handlers of the buttons reach this and never the view.
    private readonly StrongBox<LastRunViewModel?> _model = new();
    private readonly ModelFollower _follower;
    private readonly UILabel _text = Styles.Text(UIFontTextStyle.Subheadline, UIColor.Label);
    private UIButton? _report;

    // UIKit makes the views of a registered class.
    public LastRunView(NativeHandle handle)
        : base(handle)
    {
        _follower = new ModelFollower(Draw);
    }

    public void Show(LastRunViewModel model)
    {
        _model.Value = model;
        if (_report is null)
        {
            Build(model);
        }

        Draw();
        Follow();
    }

    public override void MovedToWindow()
    {
        base.MovedToWindow();
        Follow();
    }

    private void Follow()
    {
        if (Window is not null && _model.Value is { } model)
        {
            _follower.Start(model);
        }
        else
        {
            _follower.Stop();
        }
    }

    // Also when the text has another size.
    public void Draw()
    {
        if (_model.Value is not { } model || _report is null)
        {
            return;
        }

        var isAnother = _text.Text is { Length: > 0 } before && before != model.Text;
        _text.Text = model.Text;
        _report.Configuration = TitleRow.Button(model.Report.Text);

        // What became of the report can need more lines, and the list measures this view again only when it is told to.
        if (isAnother)
        {
            (Superview as UICollectionView)?.CollectionViewLayout.InvalidateLayout();
            UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, _text);
        }
    }

    // Level with the cards of the list and with the covers, whose margins are the list's own.
    private void Build(LastRunViewModel model)
    {
        PreservesSuperviewLayoutMargins = true;
        var card = new UIView { TranslatesAutoresizingMaskIntoConstraints = false };
        card.MakeCard();
        AddSubview(card);
        _report = CreateButton(run => run.Report);
        var dismiss = CreateButton(run => run.Dismiss);
        dismiss.Configuration = Cross();
        dismiss.AccessibilityLabel = model.Dismiss.Text;
        foreach (var part in (UIView[])[_text, _report, dismiss])
        {
            part.TranslatesAutoresizingMaskIntoConstraints = false;
            card.AddSubview(part);
        }

        var margins = LayoutMarginsGuide;
        NSLayoutConstraint.ActivateConstraints(
        [
            card.LeadingAnchor.ConstraintEqualTo(margins.LeadingAnchor),
            card.TrailingAnchor.ConstraintEqualTo(margins.TrailingAnchor),
            card.TopAnchor.ConstraintEqualTo(TopAnchor, 8),
            card.BottomAnchor.ConstraintEqualTo(BottomAnchor, -8).Yielding(),
            dismiss.TopAnchor.ConstraintEqualTo(card.TopAnchor, 4),
            dismiss.TrailingAnchor.ConstraintEqualTo(card.TrailingAnchor, -4),
            dismiss.WidthAnchor.ConstraintEqualTo(Smallest),
            dismiss.HeightAnchor.ConstraintEqualTo(Smallest),
            _text.LeadingAnchor.ConstraintEqualTo(card.LeadingAnchor, 16),
            _text.TopAnchor.ConstraintEqualTo(card.TopAnchor, 16),
            _text.TrailingAnchor.ConstraintEqualTo(dismiss.LeadingAnchor, -4),
            _report.LeadingAnchor.ConstraintEqualTo(card.LeadingAnchor, 16),
            _report.TrailingAnchor.ConstraintLessThanOrEqualTo(card.TrailingAnchor, -16),
            _report.TopAnchor.ConstraintEqualTo(_text.BottomAnchor, 6),
            _report.HeightAnchor.ConstraintGreaterThanOrEqualTo(Smallest),
            _report.BottomAnchor.ConstraintEqualTo(card.BottomAnchor, -8),
        ]);
    }

    private UIButton CreateButton(Func<LastRunViewModel, ShelfMenuItem> item)
    {
        var model = _model;
        return UIButton.GetButton(
            UIButtonConfiguration.PlainButtonConfiguration,
            UIAction.Create(string.Empty, null, null, _ =>
            {
                if (model.Value is { } shown)
                {
                    item(shown).Command.Run();
                }
            }));
    }

    private static UIButtonConfiguration Cross()
    {
        var configuration = UIButtonConfiguration.PlainButtonConfiguration;
        configuration.Image = UIImage.GetSystemImage("xmark");
        configuration.PreferredSymbolConfigurationForImage =
            UIImageSymbolConfiguration.Create(UIFontTextStyle.Subheadline, UIImageSymbolScale.Small);
        configuration.BaseForegroundColor = UIColor.SecondaryLabel;
        return configuration;
    }
}
