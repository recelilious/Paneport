// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// What stands below the list of a folder in which nothing can be changed: why, and the button that leads to where that
// can be settled, if there is such a page.
internal sealed class FolderNoteView : UICollectionViewListCell
{
    // What the button's handler reaches, as in TitleHeadCell.
    private readonly StrongBox<ShelfMenuItem?> _shown = new();
    private UIListContentView? _note;
    private UIButton? _button;

    // UIKit makes the views of a registered class.
    public FolderNoteView(NativeHandle handle)
        : base(handle)
    {
    }

    public void Show(string note, ShelfMenuItem? button)
    {
        // The view's own margins hold both, so the note has none at its sides.
        var content = UIListContentConfiguration.FooterConfiguration;
        content.Text = note;
        var margins = content.DirectionalLayoutMargins;
        content.AxesPreservingSuperviewLayoutMargins = UIAxis.Neither;
        content.DirectionalLayoutMargins = new NSDirectionalEdgeInsets(margins.Top, 0, margins.Bottom, 0);
        if (_note is null || _button is null)
        {
            Build(content);
        }

        _note!.Configuration = content;
        _shown.Value = button;
        _button!.Hidden = button is null;
        _button.Configuration = TitleRow.Button(button?.Text ?? string.Empty);
    }

    private void Build(UIListContentConfiguration content)
    {
        BackgroundConfiguration = UIBackgroundConfiguration.ClearConfiguration;
        _note = new UIListContentView(content);
        _button = UIButton.GetButton(TitleRow.Button(string.Empty), null);
        var shown = _shown;
        _button.TouchUpInside += (_, _) => shown.Value?.Command.Run();
        var all = new UIStackView([_note, _button])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Alignment = UIStackViewAlignment.Leading,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        ContentView.AddSubview(all);
        var margins = ContentView.LayoutMarginsGuide;
        NSLayoutConstraint.ActivateConstraints(
        [
            _note.WidthAnchor.ConstraintEqualTo(all.WidthAnchor),
            _button.HeightAnchor.ConstraintGreaterThanOrEqualTo(44).Yielding(),
            all.LeadingAnchor.ConstraintEqualTo(margins.LeadingAnchor),
            all.TrailingAnchor.ConstraintEqualTo(margins.TrailingAnchor),
            all.TopAnchor.ConstraintEqualTo(ContentView.TopAnchor),
            all.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor).Yielding(),
        ]);
    }
}
