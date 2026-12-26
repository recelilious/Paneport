// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// iOS's page for missing content in the place of the rows. It lies behind them and not in the controller's own
// ContentUnavailableConfiguration, which covers the list, so that an empty list can be pulled down too.
internal sealed class EmptyList(UICollectionView list, string symbol)
{
    private object? _shown;

    // Neither while there are rows, and neither while the first ones are read and nothing is known.
    public void Show(string? error, ShelfEmptyState? empty)
    {
        var missing = (object?)error ?? empty;
        if (Equals(missing, _shown))
        {
            return;
        }

        _shown = missing;
        var page = error is not null ? MissingContent.Of(error, symbol: symbol)
            : empty is not null ? MissingContent.Of(empty.Title, empty.Detail, symbol, empty.Buttons)
            : null;
        list.BackgroundView = page is null ? null : new UIContentUnavailableView(page);
    }
}
