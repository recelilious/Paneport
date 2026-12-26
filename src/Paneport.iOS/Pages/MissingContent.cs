// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// iOS's own page for missing content.
internal static class MissingContent
{
    public static UIContentUnavailableConfiguration Of(
        string title,
        string? detail = null,
        string? symbol = null,
        IReadOnlyList<ShelfMenuItem>? buttons = null)
    {
        var page = UIContentUnavailableConfiguration.CreateEmptyConfiguration();
        page.Image = symbol is null ? null : UIImage.GetSystemImage(symbol);
        page.Text = title;
        page.SecondaryText = string.IsNullOrEmpty(detail) ? null : detail;
        if (buttons is [var main, ..])
        {
            page.Button = WideButton.Filled(main.Text);
            page.ButtonProperties.PrimaryAction = MenuActions.For(main);
        }

        if (buttons is [_, var other, ..])
        {
            page.SecondaryButton = WideButton.Plain(other.Text);
            page.SecondaryButtonProperties.PrimaryAction = MenuActions.For(other);
        }

        return page;
    }

    // The page as a view of its own. It scrolls, which iOS leaves off: with large text, or on a phone that is held
    // sideways, it can be taller than its place.
    public static UIContentUnavailableView ViewOf(UIContentUnavailableConfiguration page) =>
        new(page) { ScrollEnabled = true };

    // The search's own look, with iOS's second sentence taken out: the page says one.
    public static UIContentUnavailableConfiguration NoResult(string text)
    {
        var page = UIContentUnavailableConfiguration.CreateSearchConfiguration();
        page.Text = text;
        page.SecondaryText = null;
        return page;
    }
}
