// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// An entry of a view model's menu as UIKit's action.
internal static class MenuActions
{
    public static UIAction For(ShelfMenuItem item)
    {
        var action = UIAction.Create(item.Text, null, null, _ => item.Command.Run());
        action.State = item.IsChecked ? UIMenuElementState.On : UIMenuElementState.Off;
        return action;
    }
}
