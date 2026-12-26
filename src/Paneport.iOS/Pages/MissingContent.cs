// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// iOS's own page for missing content.
internal static class MissingContent
{
    public static UIContentUnavailableConfiguration Of(
        string title, string? detail = null, string? symbol = null, IReadOnlyList<ShelfMenuItem>? buttons = null)
    {
        var page = UIContentUnavailableConfiguration.CreateEmptyConfiguration();
        page.Image = symbol is null ? null : UIImage.GetSystemImage(symbol);
        page.Text = title;
        page.SecondaryText = string.IsNullOrEmpty(detail) ? null : detail;
        if (buttons is [var main, ..])
        {
            page.Button = Filled(main.Text);
            page.ButtonProperties.PrimaryAction = MenuActions.For(main);
        }

        if (buttons is [_, var other, ..])
        {
            var plain = UIButtonConfiguration.PlainButtonConfiguration;
            plain.Title = other.Text;
            plain.BaseForegroundColor = UIColor.Label;
            page.SecondaryButton = plain;
            page.SecondaryButtonProperties.PrimaryAction = MenuActions.For(other);
        }

        return page;
    }

    // The search's own look, with iOS's second sentence taken out: the page says one.
    public static UIContentUnavailableConfiguration NoResult(string text)
    {
        var page = UIContentUnavailableConfiguration.CreateSearchConfiguration();
        page.Text = text;
        page.SecondaryText = null;
        return page;
    }

    // Filled, not glass: glass takes the light or dark look of its own colour, so a black or white
    // one drew its title too faint to read.
    private static UIButtonConfiguration Filled(string title)
    {
        var configuration = UIButtonConfiguration.FilledButtonConfiguration;
        configuration.Title = title;
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Capsule;
        configuration.ButtonSize = UIButtonConfigurationSize.Large;
        configuration.BaseBackgroundColor = UIColor.Label;
        configuration.BaseForegroundColor = UIColor.SystemBackground;
        return configuration;
    }
}
