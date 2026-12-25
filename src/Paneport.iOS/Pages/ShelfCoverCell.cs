// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A tile of the covers: the cover, the name and the line, with nothing behind them.
internal sealed class ShelfCoverCell : UICollectionViewCell, IShelfCell
{
    private UIImageView? _cover;
    private UILabel? _name;
    private UILabel? _line;
    private UIProgressView? _progress;

    // UIKit makes the cells of a registered class.
    public ShelfCoverCell(NativeHandle handle)
        : base(handle)
    {
        Binding = new RowBinding(Render);
    }

    public RowBinding Binding { get; }

    public override void PrepareForReuse()
    {
        base.PrepareForReuse();
        Binding.Rest();
    }

    private void Render()
    {
        if (Binding.Row is not { } row)
        {
            return;
        }

        if (_cover is null || _name is null || _line is null || _progress is null)
        {
            Build();
        }

        _cover!.Image = PlainCover.Draw(row.CoverInitial, row.Colors, 150, 200, 0);
        _name!.Font = Styles.Semibold(UIFontTextStyle.Subheadline, 15);
        _name.Text = row.Name;

        // An empty line keeps its height, so that the tiles of a row of the grid stand level.
        _line!.Text = row.ShortLine.Length > 0 ? row.ShortLine : " ";
        _progress!.Hidden = row.Action != ShelfAction.ShowDownload;
        _progress.Progress = (float)row.Progress;

        IsAccessibilityElement = true;
        AccessibilityLabel = row.Name;
        AccessibilityValue = row.Action == ShelfAction.ShowDownload ? $"{row.Line}, {row.ActionText}" : row.Line;
        AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    private void Build()
    {
        BackgroundConfiguration = UIBackgroundConfiguration.ClearConfiguration;
        _cover = new UIImageView
        {
            ContentMode = UIViewContentMode.ScaleAspectFill,
            ClipsToBounds = true,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        _cover.Layer.CornerRadius = 10;
        _name = Styles.Label(Styles.Semibold(UIFontTextStyle.Subheadline, 15), UIColor.Label);
        _line = Styles.Label(Styles.Font(UIFontTextStyle.Footnote), UIColor.SecondaryLabel);

        // The covers are dark in both looks, so the bar is white in both.
        _progress = new UIProgressView(UIProgressViewStyle.Default)
        {
            ProgressTintColor = UIColor.White,
            TrackTintColor = UIColor.White.ColorWithAlpha(0.3f),
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        ContentView.AddSubview(_cover);
        ContentView.AddSubview(_name);
        ContentView.AddSubview(_line);
        ContentView.AddSubview(_progress);

        // Just below required, as the cell's height is an estimate until this has been measured.
        var bottom = _line.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor);
        bottom.Priority = 999;
        NSLayoutConstraint.ActivateConstraints(
        [
            _cover.TopAnchor.ConstraintEqualTo(ContentView.TopAnchor),
            _cover.LeadingAnchor.ConstraintEqualTo(ContentView.LeadingAnchor),
            _cover.TrailingAnchor.ConstraintEqualTo(ContentView.TrailingAnchor),
            _cover.HeightAnchor.ConstraintEqualTo(_cover.WidthAnchor, 4f / 3f),
            _name.TopAnchor.ConstraintEqualTo(_cover.BottomAnchor, 6),
            _name.LeadingAnchor.ConstraintEqualTo(ContentView.LeadingAnchor),
            _name.TrailingAnchor.ConstraintEqualTo(ContentView.TrailingAnchor),
            _line.TopAnchor.ConstraintEqualTo(_name.BottomAnchor, 1),
            _line.LeadingAnchor.ConstraintEqualTo(ContentView.LeadingAnchor),
            _line.TrailingAnchor.ConstraintEqualTo(ContentView.TrailingAnchor),
            bottom,
            _progress.LeadingAnchor.ConstraintEqualTo(_cover.LeadingAnchor, 8),
            _progress.TrailingAnchor.ConstraintEqualTo(_cover.TrailingAnchor, -8),
            _progress.BottomAnchor.ConstraintEqualTo(_cover.BottomAnchor, -8),
        ]);
    }
}
