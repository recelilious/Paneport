// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using CoreGraphics;
using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A row of the list: the cover, the name, the grey line, and at the end the button, the percentage or nothing.
internal class ShelfListCell : UICollectionViewListCell, IShelfCell
{
    // What the button's handler reaches, as in TitleHeadCell.
    private readonly StrongBox<ShelfRowViewModel?> _row = new();
    private readonly CoverSlot _cover;
    private UIButton? _button;
    private UICellAccessoryCustomView? _accessory;
    private CGSize _buttonSize;

    // UIKit makes the cells of a registered class.
    public ShelfListCell(NativeHandle handle)
        : base(handle)
    {
        _cover = new CoverSlot(() => ContentView, _ => Render());
        Binding = new RowBinding(Render, _cover.Rest);
    }

    public RowBinding Binding { get; }

    // Made once for the cell.
    protected UIButton RowButton
    {
        get
        {
            if (_button is null)
            {
                _button = UIButton.GetButton(TitleRow.Button(string.Empty), null);
                var shown = _row;
                _button.TouchUpInside += (_, _) => shown.Value?.RunCommand.Run();
            }

            return _button;
        }
    }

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

        _row.Value = row;
        var cover = _cover.Draw(row.Cover, row.CoverInitial, row.Colors, CoverSize.Row);
        var heard = LayOut(row, TitleRow.Content(row.Name, row.Line, cover));

        // The row and its button are two things for VoiceOver.
        IsAccessibilityElement = false;
        heard.IsAccessibilityElement = true;
        heard.AccessibilityLabel = row.Name;
        heard.AccessibilityValue = row.Line;
        heard.AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    // Lays the row out, and returns the view that VoiceOver hears as the row.
    protected virtual UIView LayOut(ShelfRowViewModel row, UIListContentConfiguration content)
    {
        var margins = content.DirectionalLayoutMargins;
        content.DirectionalLayoutMargins = new NSDirectionalEdgeInsets(10, margins.Leading, 10, margins.Trailing);
        ContentConfiguration = content;
        DrawAccessory(row);
        return ContentView;
    }

    // A percentage stands at the given side of its button.
    protected void DrawButton(ShelfRowViewModel row, UIControlContentHorizontalAlignment percentageAt)
    {
        var percentage = row.Action == ShelfAction.ShowDownload;
        RowButton.Configuration = percentage ? Percentage(row.ActionText) : TitleRow.Button(row.ActionText);
        RowButton.HorizontalAlignment = percentage ? percentageAt : UIControlContentHorizontalAlignment.Center;
        RowButton.AccessibilityLabel = row.ActionLabel;
    }

    private void DrawAccessory(ShelfRowViewModel row)
    {
        if (!row.HasAction)
        {
            _accessory = null;
            Accessories = [];
            return;
        }

        DrawButton(row, UIControlContentHorizontalAlignment.Right);

        // An accessory keeps the frame that it is made with, so a new size needs a new accessory.
        var button = RowButton;
        var fitting = button.SizeThatFits(new CGSize(0, 0));
        var size = new CGSize(
            fitting.Width < 44 ? 44 : fitting.Width,
            fitting.Height < 44 ? 44 : fitting.Height);
        if (_accessory is not null && _buttonSize == size)
        {
            return;
        }

        Accessories = [];
        _buttonSize = size;
        button.Frame = new CGRect(CGPoint.Empty, size);
        _accessory = new UICellAccessoryCustomView(button, UICellAccessoryPlacement.Trailing)
        {
            MaintainsFixedSize = true,
        };
        Accessories = [_accessory];
    }

    // It looks like a label.
    private static UIButtonConfiguration Percentage(string text)
    {
        var configuration = UIButtonConfiguration.PlainButtonConfiguration;
        configuration.AttributedTitle = Styles.ButtonTitle(text, Styles.Font(UIFontTextStyle.Subheadline));
        configuration.BaseForegroundColor = UIColor.SecondaryLabel;
        configuration.ContentInsets = new NSDirectionalEdgeInsets(0, 0, 0, 0);
        return configuration;
    }
}
