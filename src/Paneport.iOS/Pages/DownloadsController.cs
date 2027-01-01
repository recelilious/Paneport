// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The downloads (native-pages.md section 13). It shows the view model and runs its commands.
internal sealed class DownloadsController : UIViewController, IAskingPage
{
    private readonly DownloadsPageViewModel _model;
    private readonly ModelFollower _follower;
    private readonly RowsList _list = new();
    private readonly EmptyList _empty;
    private readonly QuestionAlert _question;
    private readonly RefusalAlert _refusal;
    private IReadOnlyList<DownloadGroup>? _groups;

    public DownloadsController(DownloadsPageViewModel model, ILog log)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
        _empty = new EmptyList(_list, "arrow.down.circle");
        _question = new QuestionAlert(this, model);
        _refusal = new RefusalAlert(this, model);
        _list.Reads(model.RefreshCommand, log);
        NavigationItem.Title = model.Header;
        NavigationItem.LargeTitle = model.Header;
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
            static (environment, _) => (environment as DownloadsController)?._list.TextSizeChanged());
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        HeadTrace.Note("page will appear");
        _list.Appear();
        _follower.Start(_model);
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        HeadTrace.Note("page did appear");
        _question.Show();
        _refusal.Show();
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        _follower.Stop();
        _list.Disappear();
    }

    private static ListGroup GroupOf(DownloadGroup group) =>
        new(group.Kind.ToString(), group.Title, group.Rows, group.Footer);

    private void Draw()
    {
        if (!ReferenceEquals(_model.Groups, _groups))
        {
            _groups = _model.Groups;
            HeadTrace.Note($"snapshot of {_groups.Count} groups{(ViewIfLoaded?.Window is null ? string.Empty : ", animated")}");
            _list.SetGroups([.. _groups.Select(GroupOf)], ViewIfLoaded?.Window is not null);
        }

        var hasRows = _groups.Count > 0;
        _empty.Show(hasRows ? null : _model.LoadError, hasRows ? null : _model.Empty);
        _question.Show();
        _refusal.Show();
    }
}
