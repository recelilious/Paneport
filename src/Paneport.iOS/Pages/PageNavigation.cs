// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using Paneport.Core.Logging;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The pages of one tab. The stack says what was pushed and taken away; UIKit says where the player went back.
internal sealed class PageNavigation : UINavigationController
{
    // How long to wait before a change that UIKit did not take is made again.
    private const long RetryNanoseconds = 100_000_000;

    private readonly PageStack _stack;
    private readonly ILog _log;
    private readonly Action<UIViewController>? _firstPage;
    private readonly Dictionary<PageViewModel, UIViewController> _controllers = [];

    // The pages that UIKit has, or had until the player went back.
    private readonly HashSet<PageViewModel> _taken = [];
    private readonly ShownPages _shown = new();
    private bool _following;
    private bool _retries;

    // firstPage may add to the controller of the tab's first page, which the test flavor does.
    public PageNavigation(PageStack stack, ILog log, Action<UIViewController>? firstPage)
    {
        _stack = stack;
        _log = log;
        _firstPage = firstPage;
        NavigationBar.PrefersLargeTitles = true;
        Delegate = _shown;
        Follow(animated: false);
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        if (!_following)
        {
            _following = true;
            _stack.Pushed += OnPushed;
            _stack.WentBack += OnWentBack;
        }

        // Pages may have come and gone while the tab was away.
        Follow(animated: false);
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        if (_following)
        {
            _following = false;
            _stack.Pushed -= OnPushed;
            _stack.WentBack -= OnWentBack;
        }
    }

    // UIKit has shown a controller, also after a swipe back or a tap on the back button.
    public void NoteShown(UIViewController controller)
    {
        // A page that is already covered again says nothing.
        if (Equals(controller, TopViewController))
        {
            NoteTaken();
            NoteGone();
            Prune();
        }
    }

    // After the frame's own changes, and whenever UIKit begins to show a page: a push that it left out while another
    // page moved may come by itself later.
    public void NoteTaken() => _taken.UnionWith(_controllers.Keys.Where(Has));

    private void OnPushed(object? sender, PageViewModel page)
    {
        PushViewController(ControllerFor(page), ViewIfLoaded?.Window is not null);
        NoteTaken();
        RetryIfLeftOut();
    }

    private void OnWentBack(object? sender, PageViewModel page)
    {
        var controller = ControllerFor(page);
        if (ViewControllers?.Contains(controller) == true)
        {
            PopToViewController(controller, ViewIfLoaded?.Window is not null);
            RetryIfLeftOut();
        }
        else
        {
            Follow(animated: false);
        }
    }

    // While another page still moves, or an alert or a sheet comes or goes anywhere in the window, UIKit takes no
    // change of the pages, and says so only in its log. So such a change is made again when nothing moves any more,
    // unless UIKit has made it by itself. Only the page on top counts: a page below it may be gone already, when the
    // player went back and opened another one at once.
    private void RetryIfLeftOut()
    {
        if (_retries || Equals(TopViewController, ControllerFor(_stack.Top)))
        {
            return;
        }

        _retries = true;
        DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, RetryNanoseconds), () =>
        {
            _retries = false;

            // A tab that is away follows when it is back.
            if (!_following)
            {
                return;
            }

            if (this.GetTransitionCoordinator() is null)
            {
                Follow(animated: true);
            }
            else
            {
                RetryIfLeftOut();
            }
        });
    }

    private void Follow(bool animated)
    {
        NoteGone();
        UIViewController[] wanted = [.. _stack.Pages.Select(ControllerFor)];
        if (ViewControllers?.SequenceEqual(wanted) != true)
        {
            SetViewControllers(wanted, animated);
            NoteTaken();
            RetryIfLeftOut();
        }

        Prune();
    }

    // What UIKit had and has no more, the player took away. A page that it never had is still to come.
    private void NoteGone()
    {
        List<PageViewModel> gone = [.. _taken.Where(page => !Has(page))];
        _taken.ExceptWith(gone);
        _stack.NoteGone(gone);
    }

    private bool Has(PageViewModel page) => ViewControllers?.Contains(_controllers[page]) == true;

    private UIViewController ControllerFor(PageViewModel page)
    {
        if (!_controllers.TryGetValue(page, out var controller))
        {
            _controllers[page] = controller = PageControllers.For(page, _log);
            if (ReferenceEquals(page, _stack.Pages[0]))
            {
                _firstPage?.Invoke(controller);
            }
        }

        return controller;
    }

    private void Prune()
    {
        var pages = _stack.Pages;
        foreach (var page in _controllers.Keys.Where(page => !pages.Contains(page)).ToList())
        {
            _controllers.Remove(page);
            _taken.Remove(page);
        }
    }
}
