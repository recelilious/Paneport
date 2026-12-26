// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// An entry of a view model's menu as UIKit's action.
internal static class MenuActions
{
    public static UIAction For(ShelfMenuItem item)
    {
        var action = UIAction.Create(item.Text, null, null, _ => item.Command.Run());
        action.Subtitle = item.Detail.Length > 0 ? item.Detail : null;
        action.Attributes = item.IsDestructive ? UIMenuElementAttributes.Destructive : 0;
        action.State = item.IsChecked ? UIMenuElementState.On : UIMenuElementState.Off;
        return action;
    }

    // A menu whose sections show inside it, without titles.
    public static UIMenu Sections(IReadOnlyList<IReadOnlyList<ShelfMenuItem>> sections) =>
        UIMenu.Create([.. sections.Select(Section)]);

    private static UIMenu Section(IReadOnlyList<ShelfMenuItem> items) =>
        UIMenu.Create(
            string.Empty, null, (NSString?)null, UIMenuOptions.DisplayInline, [.. items.Select(For)]);
}
