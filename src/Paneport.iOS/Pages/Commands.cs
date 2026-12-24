// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;

namespace Paneport.IOS.Pages;

// UIKit's buttons and rows know nothing of a command and stay tappable while it runs, so each asks here first.
// Without that a second quick tap would open a page or start a download twice.
internal static class Commands
{
    public static void Run(this ICommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }
}
