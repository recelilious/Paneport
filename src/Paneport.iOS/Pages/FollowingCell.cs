// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using CoreGraphics;
using ObjCRuntime;
using UIKit;

namespace Paneport.IOS.Pages;

// A cell that follows what it shows only while it is displayed.
internal abstract class FollowingCell : UICollectionViewListCell
{
    private readonly ModelFollower _follower;
    private INotifyPropertyChanged? _shown;
    private bool _listening;
    private nfloat _measured;

    protected FollowingCell(NativeHandle handle)
        : base(handle)
    {
        _follower = new ModelFollower(Render);
    }

    public void Listen()
    {
        _listening = true;
        if (_shown is not null)
        {
            _follower.Start(_shown);
        }
    }

    public void Rest()
    {
        _listening = false;
        _follower.Stop();
        Rested();
    }

    public void Redraw()
    {
        if (_shown is not null)
        {
            Render();
        }
    }

    public override UICollectionViewLayoutAttributes PreferredLayoutAttributesFittingAttributes(
        UICollectionViewLayoutAttributes layoutAttributes)
    {
        var fitting = base.PreferredLayoutAttributesFittingAttributes(layoutAttributes);
        _measured = fitting.Frame.Height;
        return fitting;
    }

    public override void PrepareForReuse()
    {
        base.PrepareForReuse();
        Rest();
    }

    protected void Follow(INotifyPropertyChanged model)
    {
        _shown = model;
        if (_listening)
        {
            _follower.Start(model);
        }
        else
        {
            Render();
        }
    }

    protected abstract void Render();

    // For a cell that builds its own parts, once it has drawn them: tells the list when they need another height than
    // it measured. The list should find that out by itself, but UIKit misses some changes and never catches up
    // (docs/design/native-pages.md section 6).
    protected void Refit()
    {
        if (!_listening || Superview is not UICollectionView list)
        {
            return;
        }

        var needed = ContentView.SystemLayoutSizeFittingSize(
            new CGSize(ContentView.Bounds.Width, 0),
            (float)UILayoutPriority.Required,
            (float)UILayoutPriority.FittingSizeLevel).Height;
        if (Math.Abs((double)(needed - _measured)) > 1)
        {
            list.CollectionViewLayout.InvalidateLayout();
        }
    }

    // The cell left the screen.
    protected virtual void Rested()
    {
    }
}
