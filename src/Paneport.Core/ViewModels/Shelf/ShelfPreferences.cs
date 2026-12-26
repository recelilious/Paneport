// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Settings;

namespace Paneport.Core.ViewModels.Shelf;

// The shelf's own settings.
internal sealed record ShelfPreferences(ShelfView View, ShelfSource Source, bool ShowsTools)
{
    public static ShelfPreferences Of(AppSettings settings) =>
        new(settings.ShelfView, settings.ShelfSource, settings.ShelfShowsTools);
}
