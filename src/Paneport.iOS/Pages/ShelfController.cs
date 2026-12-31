// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.Settings;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The shelf (native-pages.md section 4). It shows the view model and runs its commands.
internal sealed class ShelfController : UIViewController
{
    private readonly ShelfViewModel _model;
    private readonly ModelFollower _follower;
    private readonly ShelfList _list = new(headers: true, menus: true);
    private readonly EmptyList _empty;
    private readonly UIBarButtonItem _more;
    private readonly RefusalAlert _refusal;
    private readonly ModelSheet _adding;
    private IReadOnlyList<IReadOnlyList<ShelfMenuItem>>? _menu;
    private IReadOnlyList<ShelfGroup>? _groups;

    public ShelfController(ShelfViewModel model, ILog log)
    {
        _model = model;
        _empty = new EmptyList(_list, EmptyShelfView.Symbol);
        _list.Reads(model.RefreshCommand, log);
        _follower = new ModelFollower(Draw);
        _refusal = new RefusalAlert(this, model);
        _adding = new ModelSheet(
            () => model.Adding,
            adding => new AddProgramController((ImportViewModel)adding, model.CloseAddingCommand),
            model.CloseAddingCommand.Run,
            _refusal.Show);

        NavigationItem.Title = model.Header;
        NavigationItem.LargeTitle = model.Header;
        _more = new UIBarButtonItem(UIImage.GetSystemImage("ellipsis"), (UIMenu?)null)
        {
            AccessibilityLabel = model.MenuLabel,
        };

        // The first button is the rightmost one.
        List<UIBarButtonItem> buttons = [_more];
        if (model.AddItems.Count > 0)
        {
            var menu = UIMenu.Create([.. model.AddItems.Select(MenuActions.For)]);
            buttons.Add(new UIBarButtonItem(UIImage.GetSystemImage("plus"), menu)
            {
                AccessibilityLabel = model.AddLabel,
            });
        }

        NavigationItem.RightBarButtonItems = [.. buttons];
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.SystemGroupedBackground;
        _list.Frame = View.Bounds;
        _list.SetMargin(SystemMinimumLayoutMargins.Leading);
        View.AddSubview(_list);
        RegisterForTraitChanges(
            [typeof(UITraitPreferredContentSizeCategory)],
            static (environment, _) => (environment as ShelfController)?._list.TextSizeChanged());
    }

    public override void ViewLayoutMarginsDidChange()
    {
        base.ViewLayoutMarginsDidChange();
        _list.SetMargin(SystemMinimumLayoutMargins.Leading);
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        _list.Appear();
        _follower.Start(_model);
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        _adding.Show(View?.Window?.RootViewController);
        _refusal.Show();
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        _follower.Stop();
        _list.Disappear();

        // A page that opens at the moment the sheet closes may cover the shelf before it has drawn.
        if (_model.Adding is null)
        {
            _adding.Show(null);
        }
    }

    private void Draw()
    {
        // The line comes with the first rows.
        NavigationItem.SetLine(_model.Subtitle);
        if (!ReferenceEquals(_model.Menu, _menu))
        {
            _menu = _model.Menu;
            _more.Menu = MenuActions.Sections(_menu);
        }

        _list.SetCovers(_model.View == ShelfView.Covers);
        _list.SetTrouble(_model.TroubleText);

        // Above rows only: an empty shelf has a page of its own there.
        var hasRows = _model.Groups.Count > 0;
        _list.SetLastRun(hasRows ? _model.LastRun : null);

        // With the check program as its only row, that page stands below it.
        _list.SetEmpty(hasRows ? _model.Empty : null);
        if (!ReferenceEquals(_model.Groups, _groups))
        {
            _groups = _model.Groups;
            _list.SetGroups(_groups, ViewIfLoaded?.Window is not null);
        }

        _empty.Show(hasRows ? null : _model.LoadError, hasRows ? null : _model.Empty);

        // The sheet first: an alert that shows over a sheet goes away with it.
        _adding.Show(ViewIfLoaded?.Window?.RootViewController);
        _refusal.Show();
    }
}
