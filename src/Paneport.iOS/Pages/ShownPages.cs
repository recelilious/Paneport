// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using UIKit;

namespace Paneport.IOS.Pages;

// The delegate of a tab's navigation controller.
internal sealed class ShownPages : UINavigationControllerDelegate
{
    public override void WillShowViewController(
        UINavigationController navigationController, UIViewController viewController, bool animated) =>
        (navigationController as PageNavigation)?.NoteTaken();

    public override void DidShowViewController(
        UINavigationController navigationController, UIViewController viewController, bool animated) =>
        (navigationController as PageNavigation)?.NoteShown(viewController);
}
