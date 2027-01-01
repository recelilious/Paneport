// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using ObjCRuntime;
using UIKit;

namespace Paneport.IOS.Pages;

// A cell that follows what it shows only while it is displayed.
internal abstract class FollowingCell : UICollectionViewListCell
{
    private readonly ModelFollower _follower;
    private INotifyPropertyChanged? _shown;
    private bool _listening;

    // Never merged. 0: as before, 1: the cell tells its list, 2: the cell asks for its own measure.
    public static int Way { get; set; }

    protected FollowingCell(NativeHandle handle)
        : base(handle)
    {
        _follower = new ModelFollower(Draw);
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

    // For a cell with parts that come and go. UIKit asks a cell for its height again when something changes in it, but
    // while a page comes in it misses such a change now and then, and never catches up. Before the cell is displayed,
    // the list measures it anyway.
    protected void MeasureAgain()
    {
        if (_listening && Way == 1)
        {
            (Superview as UICollectionView)?.CollectionViewLayout.InvalidateLayout();
        }
    }

    private void Draw()
    {
        Render();
        if (_listening && Way == 2)
        {
            InvalidateIntrinsicContentSize();
        }
    }

    // The cell left the screen.
    protected virtual void Rested()
    {
    }
}
