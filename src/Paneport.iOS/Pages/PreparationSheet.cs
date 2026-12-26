// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Paneport.Core.Logging;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The sheet that gets the phone ready for a game (native-pages.md section 20). Its first page says how tall it is.
internal sealed class PreparationSheet(FrameViewModel frame, ILog log) : UIAdaptivePresentationControllerDelegate
{
    // On a phone that is held sideways, where a sheet would fill the screen or be as wide as it.
    private const int Width = 430;

    public UIViewController Create(PageStack pages)
    {
        var sheet = new PageNavigation(pages, log, firstPage: null)
        {
            ModalPresentationStyle = UIModalPresentationStyle.PageSheet,
            PreferredContentSize = new CGSize(Width, 0),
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
