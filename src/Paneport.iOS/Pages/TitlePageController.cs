// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The page of a title (native-pages.md section 11). It shows the view model and runs its commands.
internal sealed class TitlePageController : UIViewController, IAskingPage
{
    private readonly TitlePageViewModel _model;
    private readonly TitlePageContents _contents;
    private readonly ModelFollower _follower;
    private readonly ModelFollower _settingsFollower;
    private readonly ModelFollower _switchFollower;
    private readonly UIBarButtonItem _more;
    private readonly QuestionAlert _question;
    private UICollectionView? _list;
    private UICollectionViewDiffableDataSource<NSString, NSString>? _source;
    private TitlePageCells? _cells;
    private IReadOnlyList<IReadOnlyList<ShelfMenuItem>>? _menu;
    private string _shape = string.Empty;
    private string _footers = string.Empty;
    private string _parts = string.Empty;

    public TitlePageController(TitlePageViewModel model)
    {
        _model = model;
        _contents = new TitlePageContents(model);
        _follower = new ModelFollower(Draw);
        _settingsFollower = new ModelFollower(Draw);
        _switchFollower = new ModelFollower(_contents.DrawSwitch);
        _question = new QuestionAlert(this, model);

        NavigationItem.LargeTitleDisplayMode = UINavigationItemLargeTitleDisplayMode.Never;
        // With its name, the way back from the advanced settings would push their heading out of the middle.
        NavigationItem.BackButtonTitle = model.Header;
        NavigationItem.BackButtonDisplayMode = UINavigationItemBackButtonDisplayMode.Minimal;
        _more = new UIBarButtonItem(UIImage.GetSystemImage("ellipsis"), (UIMenu?)null)
        {
            AccessibilityLabel = model.MenuLabel,
        };
    }

    public void Answer(bool yes) => _question.Answer(yes);

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        HeadTrace.Note("page loads");
        View!.BackgroundColor = UIColor.SystemGroupedBackground;
        _list = new UICollectionView(View.Bounds, new UICollectionViewCompositionalLayout(_contents.CreateSection))
        {
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
            BackgroundColor = UIColor.SystemGroupedBackground,

            // The line under the button comes and goes, and the head grows and shrinks with it.
            SelfSizingInvalidation = HeadTrace.Way == 6
                ? UICollectionViewSelfSizingInvalidation.Enabled
                : UICollectionViewSelfSizingInvalidation.EnabledIncludingConstraints,
        };
        TitlePageContents.Register(_list);
        _source = new UICollectionViewDiffableDataSource<NSString, NSString>(_list, _contents.CreateCell)
        {
            SupplementaryViewProvider = _contents.CreateSupplement,
        };
        _cells = new TitlePageCells(_model, _source);
        _list.Delegate = _cells;
        View.AddSubview(_list);
        RegisterForTraitChanges(
            [typeof(UITraitPreferredContentSizeCategory)],
            static (environment, _) => (environment as TitlePageController)?.TextSizeChanged());
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        HeadTrace.Note("page will appear");
        _cells?.ListenAll();
        _follower.Start(_model);
        if (_model.Settings is { } settings)
        {
            _settingsFollower.Start(settings);
        }

        _switchFollower.Start(_model.SwitchCommand);
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        HeadTrace.Note("page did appear");
        _question.Show();
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        _follower.Stop();
        _settingsFollower.Stop();
        _switchFollower.Stop();
        _cells?.RestAll();
    }

    private void Draw()
    {
        HeadTrace.Note("page draws");
        if (!ReferenceEquals(_model.Menu, _menu))
        {
            _menu = _model.Menu;
            _more.Menu = MenuActions.Sections(_menu);
            NavigationItem.RightBarButtonItem = _menu.Count > 0 ? _more : null;
        }

        DrawList();
        _contents.DrawSwitch();
        _question.Show();
    }

    private void DrawList()
    {
        if (_list is null || _source is null)
        {
            return;
        }

        var sections = Wanted();
        var shape = string.Join('|', sections.Select(section => $"{section.Name}:{string.Join(',', section.Items)}"));
        var names = sections.Select(section => section.Name).ToList();
        var footers = string.Join('|', [.. names.Where(_contents.HasFooter), _model.SwitchNote]);
        var changed = shape != _shape;
        if (changed)
        {
            _shape = shape;
            var snapshot = new NSDiffableDataSourceSnapshot<NSString, NSString>();
            _contents.Sections = names;
            foreach (var (name, items) in sections)
            {
                var section = new NSString(name);
                snapshot.AppendSections([section]);
                snapshot.AppendItems([.. items.Select(item => new NSString(item))], section);
            }

            _source.ApplySnapshot(snapshot, ViewIfLoaded?.Window is not null);
            HeadTrace.Note("snapshot");
        }

        // A footer that came or went changes the layout, and so does the switch's note once it says
        // something else; a footer that stays may say something else now.
        if (footers != _footers)
        {
            _footers = footers;
            _list.CollectionViewLayout.InvalidateLayout();
        }

        var parts = $"{_model.Line}|{_model.Progress is null}|{_model.Action}|{_model.SourceLine}|{_model.Rating?.Text}";
        if (HeadTrace.Way == 3 && parts != _parts)
        {
            _parts = parts;
            _list.CollectionViewLayout.InvalidateLayout();
            HeadTrace.Note("measures again");
        }

        for (var index = 0; index < names.Count; index++)
        {
            using var path = NSIndexPath.FromItemSection(0, index);
            if (_list.GetSupplementaryView(UICollectionElementKindSectionKey.Footer, path)
                is UICollectionViewListCell footer)
            {
                _contents.Draw(footer, names[index], isHeader: false);
            }
        }
    }

    private List<(string Name, List<string> Items)> Wanted()
    {
        List<(string, List<string>)> sections = [(TitlePageContents.HeadSection, [TitlePageContents.HeadItem])];
        if (_model is { HasSettings: true, Settings: { } settings })
        {
            // The rows of the settings stand alone, because a row's place says which one it is.
            sections.Add((
                TitlePageContents.SettingsSection,
                [.. Enumerable.Range(0, settings.Rows.Count).Select(row => $"{TitlePageContents.SettingItem}{row}")]));
            if (settings.Presets is not null)
            {
                sections.Add((TitlePageContents.PresetsSection, [TitlePageContents.PresetsItem]));
            }

            sections.Add((TitlePageContents.AdvancedSection, [TitlePageContents.AdvancedItem]));
            if (settings.CanReset)
            {
                sections.Add((TitlePageContents.ResetSection, [TitlePageContents.ResetItem]));
            }
        }

        if (_model.HasSection)
        {
            List<string> items = [];
            if (_model.OffersPrograms)
            {
                items.Add(TitlePageContents.ProgramItem);
            }

            if (_model.OffersSwitch)
            {
                items.Add(TitlePageContents.SwitchItem);
            }

            sections.Add((TitlePageContents.ProgramSection, items));
        }

        if (_model.Facts.Count > 0)
        {
            sections.Add((
                TitlePageContents.FactsSection,
                [.. _model.Facts.Select(row => TitlePageContents.FactItem + row.Name)]));
        }

        return sections;
    }

    private void TextSizeChanged()
    {
        _cells?.Redraw();
        _list?.CollectionViewLayout.InvalidateLayout();
    }
}
