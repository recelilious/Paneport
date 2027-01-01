// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A download: the cover, the name, the grey line and the button, and under them the bar of the one that runs.
internal sealed class DownloadCell : FollowingCell
{
    // What the button's handler reaches, as in TitleHeadCell.
    private readonly StrongBox<DownloadItemViewModel?> _row = new();
    private readonly UIProgressView _bar = new(UIProgressViewStyle.Default);
    private readonly UILabel _amount = Styles.Label(Styles.Font(UIFontTextStyle.Footnote), UIColor.SecondaryLabel);
    private readonly UILabel _percent = Styles.Label(Styles.Font(UIFontTextStyle.Footnote), UIColor.SecondaryLabel);
    private readonly CoverSlot _cover;
    private UIListContentView? _head;
    private UIButton? _button;
    private UIStackView? _progress;
    private UIStackView? _top;
    private NSLayoutConstraint? _headAcross;
    private IReadOnlyList<ShelfMenuItem>? _menu;

    // UIKit makes the cells of a registered class.
    public DownloadCell(NativeHandle handle)
        : base(handle)
    {
        _cover = new CoverSlot(() => ContentView, _ => Render());
    }

    public void Show(DownloadItemViewModel row)
    {
        _row.Value = row;
        Follow(row);
    }

    public bool IsWatched { get; private set; }

    public override UICollectionViewLayoutAttributes PreferredLayoutAttributesFittingAttributes(
        UICollectionViewLayoutAttributes layoutAttributes)
    {
        double asked = layoutAttributes.Frame.Height;
        var answer = base.PreferredLayoutAttributesFittingAttributes(layoutAttributes);
        if (IsWatched)
        {
            HeadTrace.Note($"asked {asked:0}, says {(double)answer.Frame.Height:0}");
        }

        return answer;
    }

    public override void ApplyLayoutAttributes(UICollectionViewLayoutAttributes? layoutAttributes)
    {
        base.ApplyLayoutAttributes(layoutAttributes);
        if (IsWatched)
        {
            HeadTrace.Note($"gets {(double?)layoutAttributes?.Frame.Height:0}");
        }
    }

    protected override void Render()
    {
        if (_row.Value is not { } row)
        {
            return;
        }

        // The cell's own margins hold them all, so the row has none.
        var cover = _cover.Draw(row.Cover, row.CoverInitial, row.Colors, CoverSize.Row);
        var content = TitleRow.Content(row.Name, row.Line, cover);
        content.AxesPreservingSuperviewLayoutMargins = UIAxis.Neither;
        content.DirectionalLayoutMargins = NSDirectionalEdgeInsets.Zero;
        if (_head is null || _button is null || _progress is null)
        {
            Build(content);
        }

        _head!.Configuration = content;

        // Beside the button the name would have hardly any room with the largest texts, so the button stands below.
        var largest = Styles.HasLargestTexts;
        _top!.Axis = largest ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal;
        _top.Alignment = largest ? UIStackViewAlignment.Leading : UIStackViewAlignment.Center;
        _headAcross!.Active = largest;
        _button!.Hidden = !row.HasAction;
        _button.Configuration = TitleRow.Button(row.ActionText);
        _button.AccessibilityLabel = row.ActionLabel;
        if (_progress!.Hidden == row.ShowsProgress)
        {
            _progress.Hidden = !row.ShowsProgress;
            MeasureAgain();
        }

        IsWatched |= row.ShowsProgress;
        if (IsWatched)
        {
            HeadTrace.Note($"drawn with {(row.ShowsProgress ? "a" : "no")} bar at {(double)Bounds.Height:0}");
        }

        _bar.Progress = (float)row.Progress;
        _amount.Text = row.AmountText;
        _percent.Text = row.PercentText;

        // The row, with what its bar says, and its button are two things for VoiceOver.
        _head.AccessibilityLabel = row.Name;
        _head.AccessibilityValue = row.ShowsProgress ? $"{row.PercentText}, {row.Line}" : row.Line;
        if (!ReferenceEquals(row.Menu, _menu))
        {
            // VoiceOver offers what the others find behind a long press or a swipe.
            _menu = row.Menu;
            _head.AccessibilityCustomActions = [.. _menu.Select(ActionFor)];
        }
    }

    protected override void Rested() => _cover.Rest();

    private static UIAccessibilityCustomAction ActionFor(ShelfMenuItem item)
    {
        UIAccessibilityCustomActionHandler run = _ =>
        {
            item.Command.Run();
            return true;
        };
        return new UIAccessibilityCustomAction(item.Text, run);
    }

    private void Build(UIListContentConfiguration content)
    {
        IsAccessibilityElement = false;
        _head = new UIListContentView(content)
        {
            IsAccessibilityElement = true,
            AccessibilityTraits = UIAccessibilityTrait.Button,
        };
        _button = UIButton.GetButton(TitleRow.Button(string.Empty), null);
        _button.SetContentHuggingPriority(1000, UILayoutConstraintAxis.Horizontal);
        _button.SetContentCompressionResistancePriority(1000, UILayoutConstraintAxis.Horizontal);
        var shown = _row;
        _button.TouchUpInside += (_, _) => shown.Value?.RunCommand.Run();

        _amount.Lines = 0;
        _amount.IsAccessibilityElement = false;
        _percent.IsAccessibilityElement = false;
        _percent.SetContentHuggingPriority(1000, UILayoutConstraintAxis.Horizontal);
        _percent.SetContentCompressionResistancePriority(1000, UILayoutConstraintAxis.Horizontal);
        var texts = new UIStackView([_amount, _percent]) { Spacing = 8 };
        _progress = new UIStackView([_bar, texts]) { Axis = UILayoutConstraintAxis.Vertical, Spacing = 8 };

        _top = new UIStackView([_head, _button]) { Spacing = 8 };
        _headAcross = _head.WidthAnchor.ConstraintEqualTo(_top.WidthAnchor);
        var all = new UIStackView([_top, _progress])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Spacing = 12,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        ContentView.AddSubview(all);
        var margins = ContentView.LayoutMarginsGuide;
        NSLayoutConstraint.ActivateConstraints(
        [
            _button.WidthAnchor.ConstraintGreaterThanOrEqualTo(44).Yielding(),
            _button.HeightAnchor.ConstraintGreaterThanOrEqualTo(44).Yielding(),
            all.LeadingAnchor.ConstraintEqualTo(margins.LeadingAnchor),
            all.TrailingAnchor.ConstraintEqualTo(margins.TrailingAnchor),
            all.TopAnchor.ConstraintEqualTo(ContentView.TopAnchor, 10),
            all.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor, -10).Yielding(),
            SeparatorLayoutGuide.LeadingAnchor.ConstraintEqualTo(
                margins.LeadingAnchor, content.ImageProperties.ReservedLayoutSize.Width + content.ImageToTextPadding),
        ]);
    }
}
