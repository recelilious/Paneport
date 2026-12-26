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
        IReadOnlyList<ShelfMenuItem>? buttons = null,
        bool isMainFilled = true)
    {
        var page = UIContentUnavailableConfiguration.CreateEmptyConfiguration();
        page.Image = symbol is null ? null : UIImage.GetSystemImage(symbol);
        page.Text = title;
        page.SecondaryText = string.IsNullOrEmpty(detail) ? null : detail;
        if (buttons is [var main, ..])
        {
            page.Button = isMainFilled ? WideButton.Filled(main.Text) : WideButton.Plain(main.Text);
            page.ButtonProperties.PrimaryAction = MenuActions.For(main);
        }

        if (buttons is [_, var other, ..])
        {
            page.SecondaryButton = WideButton.Plain(other.Text);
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
}
