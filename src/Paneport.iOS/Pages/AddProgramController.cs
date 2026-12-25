// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using Foundation;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// What the sheet that adds a program shows (native-pages.md section 12).
internal sealed class AddProgramController : UIViewController
{
    private readonly ImportViewModel _model;
    private readonly AddProgramContents _contents;
    private readonly ModelFollower _follower;
    private readonly UIBarButtonItem _close;
    private readonly UIBarButtonItem _done;
    private UICollectionView? _list;
    private UICollectionViewDiffableDataSource<NSString, NSString>? _source;
    private AddProgramTaps? _taps;
    private string _shape = string.Empty;

    public AddProgramController(ImportViewModel model, ICommand close)
    {
        _model = model;
        _contents = new AddProgramContents(model);
        _follower = new ModelFollower(Draw);

        NavigationItem.Title = TitlePageTexts.AddProgram;
        var closing = UIAction.Create(string.Empty, null, null, _ => close.Run());
        var adding = UIAction.Create(string.Empty, null, null, _ => model.ImportCommand.Run());
        _close = new UIBarButtonItem(UIBarButtonSystemItem.Close, closing);
        _done = new UIBarButtonItem(UIBarButtonSystemItem.Done, adding);
        NavigationItem.LeftBarButtonItem = _close;
        NavigationItem.RightBarButtonItem = _done;
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.SystemGroupedBackground;
        _list = new UICollectionView(View.Bounds, new UICollectionViewCompositionalLayout(_contents.CreateSection))
        {
            BackgroundColor = UIColor.SystemGroupedBackground,
            KeyboardDismissMode = UIScrollViewKeyboardDismissMode.OnDrag,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        AddProgramContents.Register(_list);
        _source = new UICollectionViewDiffableDataSource<NSString, NSString>(_list, _contents.CreateCell)
        {
            SupplementaryViewProvider = _contents.CreateSupplement,
        };
        _taps = new AddProgramTaps(_model, _source);
        _list.Delegate = _taps;
        View.AddSubview(_list);

        // The list ends at the keyboard, and at the bottom of the sheet without one.
        View.KeyboardLayoutGuide.UsesBottomSafeArea = false;
        NSLayoutConstraint.ActivateConstraints(
        [
            _list.TopAnchor.ConstraintEqualTo(View.TopAnchor),
            _list.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor),
            _list.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),
            _list.BottomAnchor.ConstraintEqualTo(View.KeyboardLayoutGuide.TopAnchor),
        ]);
        RegisterForTraitChanges(
            [typeof(UITraitPreferredContentSizeCategory)],
            static (environment, _) => (environment as AddProgramController)?.Draw());
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        _follower.Start(_model);
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        _follower.Stop();
    }

    private void Draw()
    {
        var importing = _model.IsImporting;
        _close.Enabled = !importing;
        _done.Enabled = _model.ImportCommand.CanExecute(null);
        if (NavigationController is { } sheet)
        {
            sheet.ModalInPresentation = importing;
        }

        if (_list is null || _source is null)
        {
            return;
        }

        // While a folder is read, nothing can be tapped.
        _list.UserInteractionEnabled = !_model.IsBusy || importing;

        var sections = _contents.Wanted();
        var shape = string.Join('|', sections.Select(section => $"{section.Name}:{string.Join('/', section.Items)}"));
        if (shape != _shape)
        {
            _shape = shape;
            var snapshot = new NSDiffableDataSourceSnapshot<NSString, NSString>();
            _contents.Sections = [.. sections.Select(section => section.Name)];
            foreach (var (name, items) in sections)
            {
                var section = new NSString(name);
                snapshot.AppendSections([section]);
                snapshot.AppendItems([.. items.Select(item => new NSString(item))], section);
            }

            _source.ApplySnapshot(snapshot, ViewIfLoaded?.Window is not null);
        }

        // The cells follow nothing by themselves, so what stays is drawn again.
        var drawn = _source.Snapshot;
        drawn.ReconfigureItems([.. sections.SelectMany(section => section.Items).Select(item => new NSString(item))]);
        _source.ApplySnapshot(drawn, false);
    }
}
