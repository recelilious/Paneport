// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The sheet that gets the phone ready for a game (native-pages.md section 20). Its first page says how large it is.
internal sealed class PreparationSheet(FrameViewModel frame, ILog log) : UIAdaptivePresentationControllerDelegate
{
    public UIViewController Create(PageStack pages)
    {
        var sheet = new PageNavigation(pages, log, firstPage: null)
        {
            // On a phone that lies on its side a page sheet is as wide as the phone, whatever size its page asks for.
            ModalPresentationStyle = UIModalPresentationStyle.FormSheet,
        };
        sheet.View!.TintColor = UIColor.Label;
        var presentation = sheet.SheetPresentationController!;
        presentation.PrefersGrabberVisible = true;
        presentation.PrefersEdgeAttachedInCompactHeight = true;
        presentation.WidthFollowsPreferredContentSizeWhenEdgeAttached = true;
        sheet.PresentationController!.Delegate = this;
        return sheet;
    }

    // The player swiped the sheet down.
    public override void DidDismiss(UIPresentationController presentationController) => frame.LeavePreparation();
}
