// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A folder of the file manager (native-pages.md section 24). It shows the view model and runs its commands.
internal sealed class FolderController : UIViewController, IAskingPage
{
    private readonly FolderPageViewModel _model;
    private readonly ModelFollower _follower;
    private readonly FolderContents _contents = new();
    private readonly QuestionAlert _question;
    private readonly NameAlert _name;
    private readonly RefusalAlert _refusal;
    private UICollectionView? _list;
    private UICollectionViewDiffableDataSource<NSString, NSString>? _source;
    private FolderCells? _cells;
    private FileBarView? _bar;
    private IReadOnlyList<FileEntryViewModel>? _entries;
    private IReadOnlyList<ShelfMenuItem>? _addItems;
    private string? _selectText;
    private string? _emptyText;

    public FolderController(FolderPageViewModel model)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
        _question = new QuestionAlert(this, model);
        _name = new NameAlert(this, () => model.NameQuestion);
        _refusal = new RefusalAlert(this, model);
        NavigationItem.Title = model.Header;
        NavigationItem.LargeTitleDisplayMode = UINavigationItemLargeTitleDisplayMode.Never;
    }

    // The bar and the alert of the name, for the walk.
    public FileBarView? Bar => _bar;

    public void Answer(bool yes) => _question.Answer(yes);

    public void AnswerOther() => _question.AnswerOther();

    public void AnswerName(string name) => _name.Answer(name);

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.SystemGroupedBackground;
        _list = new UICollectionView(View.Bounds, new UICollectionViewCompositionalLayout(_contents.CreateSection))
        {
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
            BackgroundColor = UIColor.SystemGroupedBackground,
            AllowsMultipleSelectionDuringEditing = true,
        };
        FolderContents.Register(_list);
        _source = new UICollectionViewDiffableDataSource<NSString, NSString>(_list, _contents.CreateCell)
        {
            SupplementaryViewProvider = _contents.CreateSupplement,
        };
        _cells = new FolderCells(_contents);
        _list.Delegate = _cells;
        View.AddSubview(_list);
        _bar = new FileBarView();
        View.AddSubview(_bar);
        NSLayoutConstraint.ActivateConstraints(
        [
            _bar.LeadingAnchor.ConstraintEqualTo(View.SafeAreaLayoutGuide.LeadingAnchor, 12),
            _bar.TrailingAnchor.ConstraintEqualTo(View.SafeAreaLayoutGuide.TrailingAnchor, -12),
            _bar.BottomAnchor.ConstraintEqualTo(View.SafeAreaLayoutGuide.BottomAnchor, -8),
        ]);
        RegisterForTraitChanges(
            [typeof(UITraitPreferredContentSizeCategory)],
            static (environment, _) => (environment as FolderController)?.TextSizeChanged());
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);

        // A swipe back that was let go has shown the tab bar, although the list is still ticked.
        TabBarController?.SetTabBarHidden(_model.IsSelecting, animated);
        _cells?.ListenAll();
        _follower.Start(_model);
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        _question.Show();
        _name.Show();
        _refusal.Show();
    }

    public override void ViewWillDisappear(bool animated)
    {
        base.ViewWillDisappear(animated);
        TabBarController?.SetTabBarHidden(false, animated);
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        _follower.Stop();
        _cells?.RestAll();
    }

    // The rows have to be able to scroll above the bar.
    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();
        if (_list is null || _bar is null)
        {
            return;
        }

        var under = _bar.Hidden ? 0 : _bar.Frame.Height + 16;
        if (_list.ContentInset.Bottom != under)
        {
            var insets = new UIEdgeInsets(0, 0, under, 0);
            _list.ContentInset = insets;
            _list.VerticalScrollIndicatorInsets = insets;
        }
    }

    private void Draw()
    {
        DrawList();
        DrawButtons();
        _bar?.Show(_model.Bar, _model.SelectionActions);
        View?.SetNeedsLayout();
        _question.Show();
        _name.Show();
        _refusal.Show();
    }

    private void DrawList()
    {
        if (_list is null || _source is null)
        {
            return;
        }

        var noted = (_model.Note, _model.NoteButton) != (_contents.Note, _contents.NoteButton);
        (_contents.Note, _contents.NoteButton) = (_model.Note, _model.NoteButton);
        if (!ReferenceEquals(_model.Entries, _entries))
        {
            _entries = _model.Entries;
            _source.ApplySnapshot(_contents.Take(_entries), ViewIfLoaded?.Window is not null);
            _contents.ForgetGone();
        }

        if (noted)
        {
            _list.CollectionViewLayout.InvalidateLayout();
            DrawNote();
        }

        if (_model.EmptyText != _emptyText)
        {
            _emptyText = _model.EmptyText;
            _list.BackgroundView = _emptyText is null
                ? null
                : MissingContent.ViewOf(MissingContent.Of(_emptyText, symbol: "folder"));
        }

        if (_list.Editing != _model.IsSelecting)
        {
            _list.Editing = _model.IsSelecting;
            TabBarController?.SetTabBarHidden(_model.IsSelecting, true);
        }

        SyncTicks();
    }

    private void DrawNote()
    {
        using var first = NSIndexPath.FromItemSection(0, 0);
        if (_list?.GetSupplementaryView(UICollectionElementKindSectionKey.Footer, first) is FolderNoteView note)
        {
            _contents.Draw(note);
        }
    }

    // UIKit's ticks are its selection, which follows the view model. Selecting from code calls no delegate.
    private void SyncTicks()
    {
        var selected = (_list!.GetIndexPathsForSelectedItems() ?? []).Select(path => (int)path.Row).ToHashSet();
        for (var row = 0; row < _contents.Entries.Count; row++)
        {
            var ticked = _contents.Entries[row].IsTicked;
            if (ticked == selected.Contains(row))
            {
                continue;
            }

            var path = NSIndexPath.FromItemSection(row, 0);
            if (ticked)
            {
                _list.SelectItem(path, false, UICollectionViewScrollPosition.None);
            }
            else
            {
                _list.DeselectItem(path, false);
            }
        }
    }

    // The handlers of the buttons reach a command, never the page.
    private void DrawButtons()
    {
        if (ReferenceEquals(_model.AddItems, _addItems) && _model.SelectText == _selectText)
        {
            return;
        }

        _addItems = _model.AddItems;
        _selectText = _model.SelectText;

        // The first button is the rightmost one.
        List<UIBarButtonItem> buttons = [];
        if (_addItems.Count > 0 && !_model.IsSelecting)
        {
            var menu = UIMenu.Create([.. _addItems.Select(MenuActions.For)]);
            buttons.Add(new UIBarButtonItem(UIImage.GetSystemImage("plus"), menu)
            {
                AccessibilityLabel = FileTexts.Add,
            });
        }

        if (_selectText.Length > 0)
        {
            var toggle = _model.ToggleSelectCommand;
            buttons.Add(new UIBarButtonItem(
                _selectText,
                UIBarButtonItemStyle.Plain,
                (_, _) => toggle.Run()));
        }

        NavigationItem.RightBarButtonItems = [.. buttons];
    }

    private void TextSizeChanged()
    {
        _cells?.Redraw();
        DrawNote();
        _list?.CollectionViewLayout.InvalidateLayout();
        _bar?.Show(_model.Bar, _model.SelectionActions);
    }
}
