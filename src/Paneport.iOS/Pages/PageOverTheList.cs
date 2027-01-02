// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// The page that stands over the list of the sheet that adds a program, while its view model has one.
internal sealed class PageOverTheList(UIViewController list, ImportViewModel model)
{
    private const long RetryNanoseconds = 100_000_000;

    private PageViewModel? _shown;
    private UIViewController? _page;
    private bool _retries;

    public void Show()
    {
        var wanted = (PageViewModel?)model.Receiving ?? model.Unzipping;
        if (!ReferenceEquals(wanted, _shown))
        {
            _shown = wanted;
            _page = wanted switch
            {
                ReceiveViewModel receiving => new ReceiveController(receiving, model.CloseReceivingCommand),
                UnzipViewModel unzipping => new UnzipController(unzipping, model.CloseUnzippingCommand),
                _ => null,
            };
        }

        if (list.NavigationController is not { ViewIfLoaded.Window: not null } sheet
            || Equals(sheet.TopViewController, _page ?? list))
        {
            return;
        }

        // While a page moves, or an alert comes or goes, UIKit takes no other page and says so only in its log, as
        // PageNavigation has it. So it is asked again until the right one is on top.
        if (sheet.GetTransitionCoordinator() is null)
        {
            sheet.SetViewControllers(_page is null ? [list] : [list, _page], true);

            // The page before may have held the sheet. The next one says for itself whether it does.
            sheet.ModalInPresentation = false;
            sheet.InteractivePopGestureRecognizer?.Enabled = true;
            sheet.InteractiveContentPopGestureRecognizer?.Enabled = true;
        }

        if (!_retries)
        {
            _retries = true;
            DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, RetryNanoseconds), () =>
            {
                _retries = false;
                Show();
            });
        }
    }
}
