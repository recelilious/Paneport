// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The search (native-pages.md section 5): the shelf's rows in one list, under iOS's own search field.
internal sealed class ShelfSearchController : UIViewController
{
    private readonly ShelfSearchViewModel _model;
    private readonly ModelFollower _follower;
    private readonly ShelfList _list = new(headers: false, menus: false);
    private readonly UISearchController _search = new((UIViewController?)null);
    private readonly ShelfSearchField _field;
    private readonly RefusalAlert _refusal;
    private IReadOnlyList<ShelfRowViewModel>? _results;
    private (string? Error, string NoResult, bool Typed) _missing = (null, string.Empty, false);

    public ShelfSearchController(ShelfSearchViewModel model)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
        _refusal = new RefusalAlert(this);
        _field = new ShelfSearchField(model);

        NavigationItem.Title = model.Header;
        NavigationItem.LargeTitle = model.Header;

        // The results stand on the page itself, so nothing is dimmed while the field is used.
        _search.ObscuresBackgroundDuringPresentation = false;

        // The scope always shows, because the shelf can choose it, and it stays when the search is cancelled.
        _search.ScopeBarActivation = UISearchControllerScopeBarActivation.Manual;
        _search.SearchBar.Placeholder = model.Prompt;
        _search.SearchBar.ScopeButtonTitles = [.. model.ScopeNames];
        _search.SearchBar.ShowsScopeBar = true;
        _search.SearchBar.Delegate = _field;
        NavigationItem.SearchController = _search;
        NavigationItem.HidesSearchBarWhenScrolling = false;
        DefinesPresentationContext = true;
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.SystemGroupedBackground;
        _list.Frame = View.Bounds;
        View.AddSubview(_list);
        RegisterForTraitChanges(
            [typeof(UITraitPreferredContentSizeCategory)],
            static (environment, _) => (environment as ShelfSearchController)?._list.TextSizeChanged());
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
        // What the player types is in the view model already, so this writes only what a view model changed.
        var bar = _search.SearchBar;
        if (bar.Text != _model.Text)
        {
            bar.Text = _model.Text;
        }

        if (bar.SelectedScopeButtonIndex != (int)_model.Scope)
        {
            bar.SelectedScopeButtonIndex = (int)_model.Scope;
        }

        if (!ReferenceEquals(_model.Results, _results))
        {
            _results = _model.Results;
            _list.SetGroups(
                _results.Count > 0 ? [new ShelfGroup(string.Empty, _results)] : [],
                ViewIfLoaded?.Window is not null);
        }

        DrawMissing();
        ShowRefusal();
    }

    private void DrawMissing()
    {
        (string? Error, string NoResult, bool Typed) missing = _model.Results.Count > 0
            ? (null, string.Empty, false)
            : (_model.LoadError, _model.NoResultText, _model.Text.Length > 0);
        if (missing == _missing)
        {
            return;
        }

        _missing = missing;
        var (error, noResult, typed) = missing;
        ContentUnavailableConfiguration = error is not null ? MissingContent.Of(error)
            : noResult.Length == 0 ? null
            : typed ? MissingContent.NoResult(noResult)
            : MissingContent.Of(noResult);
    }

    private void ShowRefusal() =>
        _refusal.Show(_model.Refusal, _model.RefusalTitle, _model.RefusalButton, _model.DismissRefusalCommand);
}
