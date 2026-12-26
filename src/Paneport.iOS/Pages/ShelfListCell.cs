// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A row of the list: the cover, the name, the grey line, and at the end the button, the percentage or nothing.
internal sealed class ShelfListCell : UICollectionViewListCell, IShelfCell
{
    private UIButton? _button;
    private UICellAccessoryCustomView? _accessory;
    private CGSize _buttonSize;

    // UIKit makes the cells of a registered class.
    public ShelfListCell(NativeHandle handle)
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

        var content = TitleRow.Content(row.Name, row.Line, row.CoverInitial, row.Colors);
        var margins = content.DirectionalLayoutMargins;
        content.DirectionalLayoutMargins = new NSDirectionalEdgeInsets(10, margins.Leading, 10, margins.Trailing);
        ContentConfiguration = content;
        DrawAccessory(row);

        // The row and its button are two things for VoiceOver.
        IsAccessibilityElement = false;
        ContentView.IsAccessibilityElement = true;
        ContentView.AccessibilityLabel = row.Name;
        ContentView.AccessibilityValue = row.Line;
        ContentView.AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    private void DrawAccessory(ShelfRowViewModel row)
    {
        if (!row.HasAction)
        {
            _accessory = null;
            Accessories = [];
            return;
        }

        var percentage = row.Action == ShelfAction.ShowDownload;
        var configuration = percentage ? Percentage(row.ActionText) : TitleRow.Button(row.ActionText);
        if (_button is null)
        {
            _button = UIButton.GetButton(configuration, null);
            _button.TouchUpInside += (_, _) => Binding.Row?.RunCommand.Run();
        }
        else
        {
            _button.Configuration = configuration;
        }

        _button.HorizontalAlignment = percentage
            ? UIControlContentHorizontalAlignment.Right
            : UIControlContentHorizontalAlignment.Center;
        _button.AccessibilityLabel = row.ActionLabel;

        // An accessory keeps the frame that it is made with, so a new size needs a new accessory.
        var fitting = _button.SizeThatFits(new CGSize(0, 0));
        var size = new CGSize(
            fitting.Width < 44 ? 44 : fitting.Width,
            fitting.Height < 44 ? 44 : fitting.Height);
        if (_accessory is not null && _buttonSize == size)
        {
            return;
        }

        Accessories = [];
        _buttonSize = size;
        _button.Frame = new CGRect(CGPoint.Empty, size);
        _accessory = new UICellAccessoryCustomView(_button, UICellAccessoryPlacement.Trailing)
        {
            MaintainsFixedSize = true,
        };
        Accessories = [_accessory];
    }

    // It looks like a label, and ends where the buttons end.
    private static UIButtonConfiguration Percentage(string text)
    {
        var configuration = UIButtonConfiguration.PlainButtonConfiguration;
        configuration.AttributedTitle = Styles.ButtonTitle(text, Styles.Font(UIFontTextStyle.Subheadline));
        configuration.BaseForegroundColor = UIColor.SecondaryLabel;
        configuration.ContentInsets = new NSDirectionalEdgeInsets(0, 0, 0, 0);
        return configuration;
    }
}
