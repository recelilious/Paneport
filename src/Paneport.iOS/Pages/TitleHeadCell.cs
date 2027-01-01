// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#pragma warning disable CS8604, CS8764, CS8765
using System.Runtime.CompilerServices;
using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The head of a title's page: the cover and the name, the main button, the bar and the line under it.
internal sealed class TitleHeadCell : FollowingCell
{
    // UIKit keeps the button's handler as long as the button, so the handler reaches this and never the cell, which
    // would then stay with it.
    private readonly StrongBox<TitlePageViewModel?> _model = new();
    private readonly CoverView _cover = new();
    private readonly UILabel _name = Styles.Label(Styles.Bold(UIFontTextStyle.Title1), UIColor.Label);
    private readonly UILabel _source = Styles.Label(Styles.Font(UIFontTextStyle.Subheadline), UIColor.SecondaryLabel);
    private readonly UIImageView _shape = new()
    {
        ContentMode = UIViewContentMode.ScaleAspectFit,
        TranslatesAutoresizingMaskIntoConstraints = false,
    };

    private readonly UILabel _words = Styles.Label(Styles.Font(UIFontTextStyle.Subheadline), UIColor.Label);
    private readonly UIProgressView _progress = new(UIProgressViewStyle.Default);
    private readonly UILabel _line = Styles.Label(Styles.Font(UIFontTextStyle.Subheadline), UIColor.SecondaryLabel);
    private UIStackView? _top;
    private UIStackView? _rating;
    private UIButton? _button;
    private (TitleAction Action, string Text, bool Busy)? _drawn;
    private IReadOnlyList<IReadOnlyList<ShelfMenuItem>>? _menu;

    // UIKit makes the cells of a registered class.
    public TitleHeadCell(NativeHandle handle)
        : base(handle)
    {
    }

    public override UICollectionViewLayoutAttributes PreferredLayoutAttributesFittingAttributes(
        UICollectionViewLayoutAttributes layoutAttributes)
    {
        double asked = layoutAttributes.Frame.Height;
        var answer = base.PreferredLayoutAttributesFittingAttributes(layoutAttributes);
        HeadTrace.Note($"asked {asked:0}, says {(double)answer.Frame.Height:0}");
        var once = HeadTrace.OnceAsked;
        HeadTrace.OnceAsked = null;
        HeadTrace.Run(once);
        return answer;
    }

    public override void ApplyLayoutAttributes(UICollectionViewLayoutAttributes? layoutAttributes)
    {
        base.ApplyLayoutAttributes(layoutAttributes);
        HeadTrace.Note($"gets {(double)(layoutAttributes?.Frame.Height ?? 0):0}");
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        HeadTrace.Note($"laid out at {(double)Bounds.Height:0}");
    }

    public void Show(TitlePageViewModel model)
    {
        _model.Value = model;
        Follow(model);
        var once = HeadTrace.OnceMade;
        HeadTrace.OnceMade = null;
        HeadTrace.Run(once);
    }

    protected override void Render()
    {
        if (_model.Value is not { } model)
        {
            return;
        }

        if (_top is null || _rating is null || _button is null)
        {
            Build();
        }

        var largest = Styles.HasLargestTexts;
        _top!.Axis = largest ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal;
        _top.Alignment = largest ? UIStackViewAlignment.Leading : UIStackViewAlignment.Center;

        _cover.Show(model.Cover, model.CoverInitial, model.Colors, CoverSize.Head);
        _name.Font = Styles.Bold(UIFontTextStyle.Title1);
        _name.Text = model.Header;
        _source.Text = model.SourceLine;
        _source.Hidden = model.SourceLine.Length == 0;
        DrawRating(model.Rating);
        DrawButton(model);
        _progress.Hidden = model.Progress is null;
        _progress.Progress = (float)(model.Progress ?? 0);
        _line.Text = model.Line;
        _line.Hidden = model.Line.Length == 0;
        HeadTrace.Note($"drawn with {(model.Line.Length == 0 ? "no" : "a")} line at {(double)Bounds.Height:0}");
    }

    protected override void Rested()
    {
        HeadTrace.Note("rests");
        _cover.Rest();
    }

    private void DrawRating(TitleRating? rating)
    {
        _rating!.Hidden = rating is null;
        if (rating is null)
        {
            return;
        }

        var (symbol, color) = rating.Level switch
        {
            TitleRatingLevel.Good => ("circle.fill", UIColor.SystemGreen),
            TitleRatingLevel.Fair => ("square.fill", UIColor.SystemOrange),
            _ => ("diamond.fill", UIColor.SystemRed),
        };
        _shape.Image = UIImage.GetSystemImage(symbol);
        _shape.TintColor = color;
        _words.Text = rating.Text;
    }

    private void DrawButton(TitlePageViewModel model)
    {
        var button = _button!;
        button.Hidden = model.Action == TitleAction.None;
        button.Enabled = model.CanAct;
        button.AccessibilityLabel = model.ActionLabel;

        // Where the button has a menu, a tap opens it and does nothing else.
        if (!ReferenceEquals(model.ActionMenu, _menu))
        {
            _menu = model.ActionMenu;
            button.Menu = _menu.Count > 0 ? MenuActions.Sections(_menu) : null;
            button.ShowsMenuAsPrimaryAction = _menu.Count > 0;
        }

        // A new configuration starts the waiting sign over, so only a change makes one.
        var wanted = (model.Action, model.ActionText, model.IsBusy);
        if (_drawn == wanted)
        {
            return;
        }

        _drawn = wanted;

        // Grey where the tap only leads to another page.
        var leads = model.Action == TitleAction.ShowDownload;
        var configuration = leads
            ? UIButtonConfiguration.GrayButtonConfiguration
            : UIButtonConfiguration.FilledButtonConfiguration;
        configuration.Title = model.ActionText;
        var symbol = model.Action switch
        {
            TitleAction.Start => "play.fill",
            TitleAction.Download or TitleAction.Update or TitleAction.Resume or TitleAction.GetSteamSoftware =>
                "arrow.down",
            TitleAction.Retry or TitleAction.CheckAgain or TitleAction.AskSteamAgain => "arrow.clockwise",
            TitleAction.SignIn => "person.crop.circle",
            _ => null,
        };
        configuration.Image = symbol is null || model.IsBusy ? null : UIImage.GetSystemImage(symbol);
        configuration.ShowsActivityIndicator = model.IsBusy;
        configuration.ImagePadding = 6;

        // UIKit puts the arrows of a menu at the end. They stand above those of the rows, and the words stay in the
        // middle, as on every other button.
        var opensMenu = model.Action == TitleAction.ChooseProgram;
        configuration.Indicator = opensMenu
            ? UIButtonConfigurationIndicator.Popup
            : UIButtonConfigurationIndicator.None;
        configuration.ContentInsets = opensMenu
            ? new NSDirectionalEdgeInsets(8, 33, 8, 16)
            : new NSDirectionalEdgeInsets(8, 8, 8, 8);
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Capsule;
        configuration.ButtonSize = UIButtonConfigurationSize.Large;
        if (leads)
        {
            configuration.BaseForegroundColor = UIColor.Label;
        }
        else
        {
            configuration.BaseBackgroundColor = UIColor.Label;
            configuration.BaseForegroundColor = Styles.OnTheColorOfTexts;
        }

        button.Configuration = configuration;
    }

    private void Build()
    {
        BackgroundConfiguration = UIBackgroundConfiguration.ClearConfiguration;
        IsAccessibilityElement = false;
        _name.Lines = 0;
        _source.Lines = 0;
        _words.Lines = 0;
        _line.Lines = 0;
        _line.TextAlignment = UITextAlignment.Center;

        _rating = Stack(UILayoutConstraintAxis.Horizontal, 6, _shape, _words);
        _rating.Alignment = UIStackViewAlignment.Center;
        var texts = Stack(UILayoutConstraintAxis.Vertical, 6, _name, _source, _rating);
        texts.Alignment = UIStackViewAlignment.Leading;
        _top = Stack(UILayoutConstraintAxis.Horizontal, 16, _cover, texts);

        _button = UIButton.GetButton(UIButtonConfiguration.FilledButtonConfiguration, null);
        var shown = _model;
        _button.TouchUpInside += (_, _) => shown.Value?.ActCommand.Run();
        var all = Stack(UILayoutConstraintAxis.Vertical, 16, _top, _button, _progress, _line);
        ContentView.AddSubview(all);
        NSLayoutConstraint.ActivateConstraints(
        [
            _cover.WidthAnchor.ConstraintEqualTo(CoverSize.Head.Width),
            _cover.HeightAnchor.ConstraintEqualTo(CoverSize.Head.Height),
            _shape.WidthAnchor.ConstraintEqualTo(10),
            _shape.HeightAnchor.ConstraintEqualTo(10).Yielding(),
            _button.HeightAnchor.ConstraintGreaterThanOrEqualTo(54).Yielding(),
            all.LeadingAnchor.ConstraintEqualTo(ContentView.LeadingAnchor),
            all.TrailingAnchor.ConstraintEqualTo(ContentView.TrailingAnchor),
            all.TopAnchor.ConstraintEqualTo(ContentView.TopAnchor),
            all.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor).Yielding(),
        ]);
    }

    private static UIStackView Stack(UILayoutConstraintAxis axis, nfloat spacing, params UIView[] views) => new(views)
    {
        Axis = axis,
        Spacing = spacing,
        TranslatesAutoresizingMaskIntoConstraints = false,
    };
}
