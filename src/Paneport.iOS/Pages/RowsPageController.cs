// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A page whose rows stand in groups: Settings, the licenses and the developer mode (native-pages.md section 14). It
// shows the view model and runs its commands.
internal sealed class RowsPageController : UIViewController, IAskingPage
{
    private readonly RowsPageViewModel _model;
    private readonly ModelFollower _follower;
    private readonly RowsList _list = new();
    private readonly QuestionAlert _question;
    private IReadOnlyList<RowGroup>? _groups;
    private string? _error;
    private bool _asked;

    // Only the first page of a tab has a large title.
    public RowsPageController(RowsPageViewModel model, bool isFirst)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
        _question = new QuestionAlert(this, model);
        NavigationItem.Title = model.Header;
        if (!isFirst)
        {
            NavigationItem.LargeTitleDisplayMode = UINavigationItemLargeTitleDisplayMode.Never;
        }
    }

    public void Answer(bool yes) => _question.Answer(yes);

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.SystemGroupedBackground;
        _list.Frame = View.Bounds;
        View.AddSubview(_list);
        RegisterForTraitChanges(
            [typeof(UITraitPreferredContentSizeCategory)],
            static (environment, _) => (environment as RowsPageController)?._list.TextSizeChanged());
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
        _question.Show();
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        _follower.Stop();
        _list.Disappear();
    }

    private void Draw()
    {
        if (_model.LoadError != _error)
        {
            _error = _model.LoadError;
            ContentUnavailableConfiguration = _error is null ? null : MissingContent.Of(_error);
        }

        if (!ReferenceEquals(_model.Groups, _groups))
        {
            // What a yes brought, such as the row of the developer mode, stands at the end.
            var isMore = _asked && _model.Groups.Count > _groups?.Count;
            _groups = _model.Groups;
            _list.SetGroups(
                [.. _groups.Select(group => new ListGroup(group.Key, group.Header, group.Rows, group.Footer))],
                ViewIfLoaded?.Window is not null,
                toTheEnd: isMore);
        }

        _asked = _model.Question is not null;
        _question.Show();
    }
}
