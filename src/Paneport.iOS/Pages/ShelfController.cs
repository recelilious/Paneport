// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.Settings;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The shelf (native-pages.md section 4). It shows the view model and runs its commands.
internal sealed class ShelfController : UIViewController
{
    private readonly ShelfViewModel _model;
    private readonly ILog _log;
    private readonly ModelFollower _follower;
    private readonly ShelfList _list = new(headers: true, menus: true);
    private readonly UIRefreshControl _refresh = new();
    private readonly UIBarButtonItem _more;
    private readonly RefusalAlert _refusal;
    private readonly AddingSheet _adding;
    private IReadOnlyList<IReadOnlyList<ShelfMenuItem>>? _menu;
    private IReadOnlyList<ShelfGroup>? _groups;
    private object? _missing;

    public ShelfController(ShelfViewModel model, ILog log)
    {
        _model = model;
        _log = log;
        _follower = new ModelFollower(Draw);
        _refusal = new RefusalAlert(this, model);
        _adding = new AddingSheet(model, _refusal.Show);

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
        _list.RefreshControl = _refresh;

        // An empty list can be pulled down too.
        _list.AlwaysBounceVertical = true;
        _refresh.ValueChanged += OnPulled;
        View.AddSubview(_list);
        RegisterForTraitChanges(
            [typeof(UITraitPreferredContentSizeCategory)],
            static (environment, _) => (environment as ShelfController)?._list.TextSizeChanged());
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
        // The line comes with the first rows. A blank one keeps its place, because UIKit puts the title too high,
        // beside the buttons, when a line comes after the first layout, and leaves it there until the list is scrolled.
        var subtitle = _model.Subtitle.Length > 0 ? _model.Subtitle : " ";
        NavigationItem.Subtitle = subtitle;
        NavigationItem.LargeSubtitle = subtitle;

        if (!ReferenceEquals(_model.Menu, _menu))
        {
            _menu = _model.Menu;
            _more.Menu = MenuActions.Sections(_menu);
        }

        _list.SetCovers(_model.View == ShelfView.Covers);
        _list.SetTrouble(_model.TroubleText);
        if (!ReferenceEquals(_model.Groups, _groups))
        {
            _groups = _model.Groups;
            _list.SetGroups(_groups, ViewIfLoaded?.Window is not null);
        }

        DrawMissing();

        // The sheet first: an alert that shows over a sheet goes away with it.
        _adding.Show(ViewIfLoaded?.Window?.RootViewController);
        _refusal.Show();
    }

    // Never together with rows; while the first list is read and nothing is known, the page is blank. It lies
    // behind the rows and not in the controller's own ContentUnavailableConfiguration, which covers the list, so
    // that an empty shelf can be pulled down too.
    private void DrawMissing()
    {
        object? missing = _model.Groups.Count > 0 ? null : (object?)_model.LoadError ?? _model.Empty;
        if (Equals(missing, _missing))
        {
            return;
        }

        _missing = missing;
        var page = missing switch
        {
            string error => MissingContent.Of(error, symbol: "square.grid.2x2"),
            ShelfEmptyState empty => MissingContent.Of(empty.Title, empty.Detail, "square.grid.2x2", empty.Buttons),
            _ => null,
        };
        _list.BackgroundView = page is null ? null : new UIContentUnavailableView(page);
    }

    private async void OnPulled(object? sender, EventArgs e)
    {
        try
        {
            await _model.RefreshCommand.ExecuteAsync(null);
        }
        catch (Exception exception)
        {
            var type = exception.GetType().Name;
            _log.Write(LogLevel.Warning, nameof(ShelfController), $"Refreshing failed with {type}.");
        }
        finally
        {
            _refresh.EndRefreshing();
        }
    }
}
