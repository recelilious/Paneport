// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// What the player types and chooses in the search field goes to the view model.
internal sealed class ShelfSearchField(ShelfSearchViewModel model) : UISearchBarDelegate
{
    public override void TextChanged(UISearchBar searchBar, string searchText) =>
        model.Text = searchText ?? string.Empty;

    public override void SelectedScopeButtonIndexChanged(UISearchBar searchBar, nint selectedScope) =>
        model.Scope = (ShelfScope)(int)selectedScope;

    // Cancel empties the field without reporting a change of its text.
    public override void CancelButtonClicked(UISearchBar searchBar) => model.Text = string.Empty;
}
