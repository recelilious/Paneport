// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// What the rows of the shelf and of the downloads share: the cover, the name and the grey line, and the button.
internal static class TitleRow
{
    public static UIListContentConfiguration Content(string name, string line, string initial, CoverColors colors)
    {
        var content = UIListContentConfiguration.SubtitleCellConfiguration;
        content.Text = name;
        content.TextProperties.Font = Styles.Font(UIFontTextStyle.Headline);
        content.TextProperties.AdjustsFontForContentSizeCategory = true;
        content.SecondaryText = line;
        content.SecondaryTextProperties.Font = Styles.Font(UIFontTextStyle.Subheadline);
        content.SecondaryTextProperties.Color = UIColor.SecondaryLabel;
        content.SecondaryTextProperties.AdjustsFontForContentSizeCategory = true;
        content.Image = PlainCover.Draw(initial, colors, 46, 56, 8);
        content.ImageProperties.ReservedLayoutSize = new CGSize(46, 56);
        content.ImageProperties.MaximumSize = new CGSize(46, 56);
        return content;
    }

    // A grey capsule, drawn smaller than the 44 pt that can be touched.
    public static UIButtonConfiguration Button(string text)
    {
        var configuration = UIButtonConfiguration.GrayButtonConfiguration;
        configuration.AttributedTitle = Styles.ButtonTitle(text, Styles.Bold(UIFontTextStyle.Subheadline));
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Capsule;
        var background = configuration.Background;
        background.BackgroundInsets = new NSDirectionalEdgeInsets(5, 0, 5, 0);
        configuration.Background = background;
        return configuration;
    }
}
