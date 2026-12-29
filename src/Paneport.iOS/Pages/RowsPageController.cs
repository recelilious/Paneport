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
    private readonly RefusalAlert? _refusal;
    private readonly FileBarView? _bar;
    private readonly PresetSheets? _presets;
    private IReadOnlyList<RowGroup>? _groups;
    private string? _error;
    private bool _asked;

    // Only the first page of a tab has a large title.
    public RowsPageController(RowsPageViewModel model, bool isFirst)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
        _question = new QuestionAlert(this, model);

        // The places of the file manager say what is held or runs. They refuse some things, as the presets do.
        _refusal = model is IRefusalSource refusing ? new RefusalAlert(this, refusing) : null;
        _bar = model is FileRowsPageViewModel ? new FileBarView() : null;
        _presets = model is PresetsPageViewModel presets ? new PresetSheets(this, presets) : null;
        NavigationItem.Title = model.Header;
        if (!isFirst)
        {
            NavigationItem.LargeTitleDisplayMode = UINavigationItemLargeTitleDisplayMode.Never;
        }
    }

    // What the page of the presets has more, for the walk.
    public PresetSheets? Presets => _presets;

    public void Answer(bool yes) => _question.Answer(yes);

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.SystemGroupedBackground;
        _list.Frame = View.Bounds;
        View.AddSubview(_list);
        if (_bar is not null)
        {
            View.AddSubview(_bar);
            NSLayoutConstraint.ActivateConstraints(
            [
                _bar.LeadingAnchor.ConstraintEqualTo(View.SafeAreaLayoutGuide.LeadingAnchor, 12),
                _bar.TrailingAnchor.ConstraintEqualTo(View.SafeAreaLayoutGuide.TrailingAnchor, -12),
                _bar.BottomAnchor.ConstraintEqualTo(View.SafeAreaLayoutGuide.BottomAnchor, -8),
            ]);
        }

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
        _presets?.Show();
        _question.Show();
        _refusal?.Show();
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        _follower.Stop();
        _list.Disappear();
    }

    // The rows have to be able to scroll above the bar.
    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();
        var under = _bar is { Hidden: false } ? _bar.Frame.Height + 16 : 0;
        if (_list.ContentInset.Bottom != under)
        {
            var insets = new UIEdgeInsets(0, 0, under, 0);
            _list.ContentInset = insets;
            _list.VerticalScrollIndicatorInsets = insets;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _presets?.Dispose();
        }

        base.Dispose(disposing);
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
        _presets?.Draw();
        _question.Show();
        _bar?.Show((_model as FileRowsPageViewModel)?.Bar, []);
        View?.SetNeedsLayout();
        _refusal?.Show();
    }
}
