// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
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
    private IReadOnlyList<IReadOnlyList<ShelfMenuItem>>? _menu;
    private IReadOnlyList<ShelfGroup>? _groups;
    private object? _missing;

    public ShelfController(ShelfViewModel model, ILog log)
    {
        _model = model;
        _log = log;
        _follower = new ModelFollower(Draw);
        _refusal = new RefusalAlert(this);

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
        ShowRefusal();
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        _follower.Stop();
        _list.Disappear();
    }

    private void Draw()
    {
        var subtitle = _model.Subtitle.Length > 0 ? _model.Subtitle : null;
        NavigationItem.Subtitle = subtitle;
        NavigationItem.LargeSubtitle = subtitle;

        if (!ReferenceEquals(_model.Menu, _menu))
        {
            _menu = _model.Menu;
            _more.Menu = UIMenu.Create([.. _menu.Select(Section)]);
        }

        _list.SetCovers(_model.View == ShelfView.Covers);
        _list.SetTrouble(_model.TroubleText);
        if (!ReferenceEquals(_model.Groups, _groups))
        {
            _groups = _model.Groups;
            _list.SetGroups(_groups, ViewIfLoaded?.Window is not null);
        }

        DrawMissing();
        ShowRefusal();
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

    private void ShowRefusal() =>
        _refusal.Show(_model.Refusal, _model.RefusalTitle, _model.RefusalButton, _model.DismissRefusalCommand);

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

    // A section of the menu shows inside it, without a title.
    private static UIMenu Section(IReadOnlyList<ShelfMenuItem> items) =>
        UIMenu.Create(
            string.Empty, null, (NSString?)null, UIMenuOptions.DisplayInline, [.. items.Select(MenuActions.For)]);
}
