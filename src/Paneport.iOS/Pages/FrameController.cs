// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The frame of the native pages (native-pages.md section 3): the tabs, the download strip, and what lies over them for
// a while.
internal sealed class FrameController : UITabBarController
{
    private readonly FrameViewModel _frame;
    private readonly UITab[] _tabs;
    private readonly DownloadStrip _strip;
    private readonly UITabAccessory _accessory;
    private readonly TabSelection _selection;
    private readonly ModelFollower _frameFollower;
    private readonly ModelFollower _stripFollower;
    private readonly PreparationSheet _sheet;
    private readonly FrameCover<PageStack> _firstStart;
    private readonly FrameCover<PageStack> _preparation;
    private readonly FrameCover<GameEndViewModel> _gameEnd;
    private bool _hasStrip;
    private bool _appeared;

    public FrameController(FrameViewModel frame, ILog log)
    {
        _frame = frame;
        _frameFollower = new ModelFollower(Draw);
        _stripFollower = new ModelFollower(Draw);
        _sheet = new PreparationSheet(frame, log);
        _firstStart = new FrameCover<PageStack>(
            () => frame.FirstStart, pages => FullCover.Of(new PageNavigation(pages, log)));
        _preparation = new FrameCover<PageStack>(() => frame.Preparation, _sheet.Create);
        _gameEnd = new FrameCover<GameEndViewModel>(
            () => frame.GameEnd, end => FullCover.Of(new GameEndController(end)));
        _strip = new DownloadStrip(frame.Strip);
        _accessory = new UITabAccessory(_strip);
        _tabs = [.. frame.Tabs.Select(tab => Create(tab, new PageNavigation(tab.Pages, log)))];
        _selection = new TabSelection(frame, _tabs);
        View!.TintColor = UIColor.Label;
        Tabs = _tabs;
        Delegate = _selection;
    }

    // What the screen below allows. iOS asks the topmost controller, and a game that is prepared turns the phone
    // while the pages still show.
    public UIInterfaceOrientationMask Orientations
    {
        get;
        set
        {
            field = value;
            SetNeedsUpdateOfSupportedInterfaceOrientations();
        }
    } = UIInterfaceOrientationMask.AllButUpsideDown;

    public override UIInterfaceOrientationMask GetSupportedInterfaceOrientations() => Orientations;

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        CoverTrace.Say($"the frame will appear: window {ViewIfLoaded?.Window is not null}, comes {IsBeingPresented}");
        _frameFollower.Start(_frame);
        _stripFollower.Start(_frame.Strip);
        _ = _frame.ShowAsync();
        if (CoverTrace.Early)
        {
            Early();
        }
    }

    // Wants the first start in the first turn of the main loop in which the frame lies in the window.
    private void Early()
    {
        if (_appeared)
        {
            CoverTrace.Say("early: the frame had appeared before that");
        }
        else if (ViewIfLoaded?.Window is not null)
        {
            CoverTrace.Say("early: the first start is wanted now");
            _frame.TrialShowFirstStart();
        }
        else
        {
            CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(Early);
        }
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        CoverTrace.Say($"the frame did appear: window {ViewIfLoaded?.Window is not null}, comes {IsBeingPresented}");

        _appeared = true;
        ShowCovers(this, isBack: true);
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        Leave();
    }

    public void Leave()
    {
        _appeared = false;
        CoverTrace.Say("the frame leaves");
        _frameFollower.Stop();
        _stripFollower.Stop();
        _gameEnd.Leave();
        _firstStart.Leave();
        _preparation.Leave();
        _frame.Hide();
    }

    // Only one shows at a time, and the others wait for it. While the frame itself still comes, iOS would hold one
    // back, so nothing is asked for before ViewDidAppear, which shows what is wanted by then.
    private void ShowCovers(UIViewController? below, bool isBack = false)
    {
        below = CoverTrace.Old || _appeared ? below : null;
        _gameEnd.Show(below, isBack);
        _firstStart.Show(below, isBack);
        _preparation.Show(below, isBack);
    }

    private void Draw()
    {
        ShowCovers(ViewIfLoaded?.Window is null ? null : this);
        // A head without a file manager has no tab for it, so a tab's number is not its kind.
        var selected = _tabs[IndexOf(_frame.SelectedTab)];
        if (!selected.Equals(SelectedTab))
        {
            SelectedTab = selected;
        }

        var wanted = _frame.ShowsStrip && _frame.Strip.HasDownload;
        if (wanted)
        {
            _strip.Render();
        }

        if (wanted != _hasStrip)
        {
            _hasStrip = wanted;
            SetBottomAccessory(wanted ? _accessory : null, ViewIfLoaded?.Window is not null);
        }
    }

    private int IndexOf(FrameTabKind kind)
    {
        var index = 0;
        while (_frame.Tabs[index].Kind != kind)
        {
            index++;
        }

        return index;
    }

    private static UITab Create(FrameTab tab, PageNavigation pages)
    {
        if (tab.Kind == FrameTabKind.Search)
        {
            // The system gives it its symbol and its place.
            return new UISearchTab(_ => pages) { Title = tab.Title };
        }

        var symbol = tab.Kind switch
        {
            FrameTabKind.Library => "square.grid.2x2",
            FrameTabKind.Downloads => "arrow.down.circle",
            FrameTabKind.Files => "folder.fill",
            _ => "gearshape",
        };
        return new UITab(tab.Title, UIImage.GetSystemImage(symbol), tab.Kind.ToString(), _ => pages);
    }
}
