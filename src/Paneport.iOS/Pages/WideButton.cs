// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The buttons of a page that offers one or two things to do: a filled one, and a plain one below it.
internal static class WideButton
{
    public static UIButton For(ShelfMenuItem item, bool isMain) =>
        UIButton.GetButton(isMain ? Filled(item.Text) : Plain(item.Text), MenuActions.For(item));

    // Filled, not glass: glass takes the light or dark look of its own colour, so a black or white
    // one drew its title too faint to read.
    public static UIButtonConfiguration Filled(string title)
    {
        var configuration = UIButtonConfiguration.FilledButtonConfiguration;
        configuration.Title = title;
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Capsule;
        configuration.ButtonSize = UIButtonConfigurationSize.Large;
        configuration.BaseBackgroundColor = UIColor.Label;
        configuration.BaseForegroundColor = UIColor.SystemBackground;
        return configuration;
    }

    public static UIButtonConfiguration Plain(string title)
    {
        var configuration = UIButtonConfiguration.PlainButtonConfiguration;
        configuration.Title = title;
        configuration.ButtonSize = UIButtonConfigurationSize.Large;
        configuration.BaseForegroundColor = UIColor.Label;
        return configuration;
    }
}
