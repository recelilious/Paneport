// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The controller of each page. What is not made of iOS's controls is drawn by Avalonia.
internal static class PageControllers
{
    public static UIViewController For(PageViewModel page, ILog log) => page switch
    {
        ShelfViewModel shelf => new ShelfController(shelf, log),
        ShelfSearchViewModel search => new ShelfSearchController(search),
        TitlePageViewModel title => new TitlePageController(title),
        FolderPageViewModel folder => new FolderController(folder),
        DownloadsPageViewModel downloads => new DownloadsController(downloads, log),
        RowsPageViewModel rows => new RowsPageController(
            rows, isFirst: rows is SettingsPageViewModel or FilePlacesPageViewModel),
        LicenseTextViewModel license => new LicenseTextController(license),
        SignInViewModel signIn => new SignInController(signIn),
        InputCheckViewModel check => new InputCheckController(check),
        FirstStartViewModel firstStart => new FirstStartController(firstStart),
        PreparationViewModel preparation => new PreparationController(preparation),
        ComingSoonViewModel => new PlainPageController(page),
        _ => new HostedPageController(page),
    };
}
