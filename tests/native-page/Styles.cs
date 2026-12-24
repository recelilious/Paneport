// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using UIKit;

namespace Paneport.NativePage;

// The few things that more than one page builds the same way.
internal static class Styles
{
    public static UIFont Font(UIFontTextStyle style) => UIFont.GetPreferredFontForTextStyle(style)!;

    public static UIFont Bold(UIFontTextStyle style)
    {
        var descriptor = Font(style).FontDescriptor.CreateWithTraits(UIFontDescriptorSymbolicTraits.Bold);
        return UIFont.FromDescriptor(descriptor, 0)!;
    }

    public static UILabel Label(string text, UIFont font, UIColor color) => new()
    {
        Text = text,
        Font = font,
        TextColor = color,
        AdjustsFontForContentSizeCategory = true,
        TranslatesAutoresizingMaskIntoConstraints = false,
    };

    // A menu entry or a segment that does nothing: the pages are only looked at.
    public static UIAction MenuItem(string title, string? symbol = null)
    {
        var image = symbol is null ? null : UIImage.GetSystemImage(symbol);
        return UIAction.Create(title, image, null, _ => { });
    }

    public static NSAttributedString ButtonTitle(string title, UIFont font)
    {
        return new NSAttributedString(title, new UIStringAttributes { Font = font });
    }

    // Filled, not glass: glass takes the light or dark look of its own colour, so a black or white
    // one drew its title too faint to read.
    public static UIButton ProminentButton(string title, string symbol)
    {
        var configuration = UIButtonConfiguration.FilledButtonConfiguration;
        configuration.Title = title;
        configuration.Image = UIImage.GetSystemImage(symbol);
        configuration.ImagePadding = 6;
        configuration.ContentInsets = new NSDirectionalEdgeInsets(8, 8, 8, 8);
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Capsule;
        configuration.ButtonSize = UIButtonConfigurationSize.Large;
        configuration.BaseBackgroundColor = UIColor.Label;
        configuration.BaseForegroundColor = UIColor.SystemBackground;
        var button = UIButton.GetButton(configuration, null);
        button.TranslatesAutoresizingMaskIntoConstraints = false;
        return button;
    }

    // A cell accessory keeps the frame it is given here, at least as large as asked for.
    public static UICellAccessoryCustomView Trailing(UIView view, nfloat minimumHeight)
    {
        view.SizeToFit();
        var size = view.Frame.Size;
        var width = size.Width < 44 ? 44 : size.Width;
        var height = size.Height < minimumHeight ? minimumHeight : size.Height;
        view.Frame = new CGRect(0, 0, width, height);
        return new UICellAccessoryCustomView(view, UICellAccessoryPlacement.Trailing) { MaintainsFixedSize = true };
    }
}
