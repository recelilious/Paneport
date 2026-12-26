// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The frame of the native pages (native-pages.md section 3): the tabs, the download strip, and the first start over
// them.
internal sealed class FrameController : UITabBarController
{
    private readonly FrameViewModel _frame;
    private readonly UITab[] _tabs;
    private readonly DownloadStrip _strip;
    private readonly UITabAccessory _accessory;
    private readonly TabSelection _selection;
    private readonly ModelFollower _frameFollower;
    private readonly ModelFollower _stripFollower;
    private readonly FirstStartCover _firstStart;
    private bool _hasStrip;

    public FrameController(FrameViewModel frame, ILog log, Action<UIViewController>? firstPage = null)
    {
        _frame = frame;
        _frameFollower = new ModelFollower(Draw);
        _stripFollower = new ModelFollower(Draw);
        _firstStart = new FirstStartCover(frame, log);
        _strip = new DownloadStrip(frame.Strip);
        _accessory = new UITabAccessory(_strip);
        _tabs = [.. frame.Tabs.Select(tab => Create(tab, new PageNavigation(tab.Pages, log, firstPage)))];
        _selection = new TabSelection(frame, _tabs);
        View!.TintColor = UIColor.Label;
        Tabs = _tabs;
        Delegate = _selection;
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        _frameFollower.Start(_frame);
        _stripFollower.Start(_frame.Strip);
        _ = _frame.ShowAsync();
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        ShowFirstStart();
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        _frameFollower.Stop();
        _stripFollower.Stop();
        _firstStart.Show(null);
        _frame.Hide();
    }

    private void ShowFirstStart() => _firstStart.Show(ViewIfLoaded?.Window is null ? null : this);

    private void Draw()
    {
        ShowFirstStart();
        var selected = _tabs[(int)_frame.SelectedTab];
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
            FrameTabKind.Files => "folder",
            _ => "gearshape",
        };
        return new UITab(tab.Title, UIImage.GetSystemImage(symbol), tab.Kind.ToString(), _ => pages);
    }
}
