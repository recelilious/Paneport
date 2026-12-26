// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A row that says something, opens a page or does something.
internal sealed class PlainRowCell : FollowingCell
{
    private readonly UIActivityIndicatorView _waiting = new(UIActivityIndicatorViewStyle.Medium);
    private UICellAccessory? _busy;
    private PlainRowViewModel? _row;

    // UIKit makes the cells of a registered class.
    public PlainRowCell(NativeHandle handle)
        : base(handle)
    {
    }

    public void Show(PlainRowViewModel row)
    {
        _row = row;
        Follow(row);
    }

    protected override void Render()
    {
        if (_row is not { } row)
        {
            return;
        }

        // iOS puts a value beside the name, or below it where there is no room. With a detail below the name the
        // value is an accessory, and with the largest texts it stands above the detail.
        var both = row.Value.Length > 0 && row.Detail.Length > 0;
        var below = !both ? row.Value + row.Detail
            : Styles.HasLargestTexts ? $"{row.Value}\n{row.Detail}"
            : row.Detail;
        var content = row.Detail.Length > 0
            ? UIListContentConfiguration.SubtitleCellConfiguration
            : UIListContentConfiguration.ValueCellConfiguration;
        content.Text = row.Name;
        content.TextProperties.Color = row.Kind == RowKind.Destructive ? UIColor.SystemRed : UIColor.Label;
        content.SecondaryText = below.Length > 0 ? below : null;
        content.SecondaryTextProperties.Color = UIColor.SecondaryLabel;
        // A detail is a sentence, which wraps at words, also when the value above it has a dot.
        content.SecondaryTextProperties.LineBreakMode = Styles.WrapOf(row.Detail.Length > 0 ? string.Empty : row.Value);
        ContentConfiguration = content;
        Accessories = [.. AccessoriesOf(row, both && !Styles.HasLargestTexts ? row.Value : string.Empty)];

        IsAccessibilityElement = true;
        AccessibilityLabel = row.Name;
        AccessibilityValue = both ? $"{row.Value}, {row.Detail}" : row.Value + row.Detail;
        AccessibilityTraits = row.Kind switch
        {
            RowKind.Fact => UIAccessibilityTrait.StaticText,
            RowKind.Web => UIAccessibilityTrait.Link,
            _ => UIAccessibilityTrait.Button,
        };
    }

    private IEnumerable<UICellAccessory> AccessoriesOf(PlainRowViewModel row, string value)
    {
        if (value.Length > 0)
        {
            yield return new UICellAccessoryLabel(value);
        }

        if (row.IsBusy)
        {
            // It stops when its cell leaves the screen.
            _waiting.StartAnimating();
            yield return _busy ??= new UICellAccessoryCustomView(_waiting, UICellAccessoryPlacement.Trailing);
        }
        else if (row.Kind == RowKind.Page)
        {
            yield return new UICellAccessoryDisclosureIndicator();
        }
        else if (row.Kind == RowKind.Web)
        {
            var sign = new UIImageView(UIImage.GetSystemImage("arrow.up.right")) { TintColor = UIColor.TertiaryLabel };
            yield return new UICellAccessoryCustomView(sign, UICellAccessoryPlacement.Trailing);
        }
    }
}
