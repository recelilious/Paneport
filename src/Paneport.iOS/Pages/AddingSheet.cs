// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The sheet that adds a program. It is there while the shelf's view model says so.
internal sealed class AddingSheet(ShelfViewModel shelf, Action gone) : UIAdaptivePresentationControllerDelegate
{
    private UINavigationController? _sheet;
    private ImportViewModel? _adding;
    private UIViewController? _root;

    // root is the window's, or null while the shelf is not in a window, where a sheet can only be taken away.
    public void Show(UIViewController? root)
    {
        var model = shelf.Adding;
        if (_sheet is not null && !ReferenceEquals(model, _adding))
        {
            // Asked of the controller below, so that what lies over the sheet goes with it. iOS may have
            // taken the sheet away already.
            if (_sheet is { IsBeingDismissed: false, PresentingViewController: { } below })
            {
                below.DismissViewController(true, gone);
            }

            _sheet = null;
        }

        if (model is null || _sheet is not null || root is null)
        {
            return;
        }

        _adding = model;
        _root = root;
        _sheet = new UINavigationController(new AddProgramController(model, shelf.CloseAddingCommand))
        {
            ModalPresentationStyle = UIModalPresentationStyle.PageSheet,
        };
        _sheet.PresentationController!.Delegate = this;
        Presenting.Topmost(root).PresentViewController(_sheet, true, null);
    }

    // The player swiped the sheet down.
    public override void DidDismiss(UIPresentationController presentationController)
    {
        _sheet = null;
        shelf.CloseAddingCommand.Run();

        // A close that was refused leaves the sheet to be shown again.
        Show(_root);
    }
}
