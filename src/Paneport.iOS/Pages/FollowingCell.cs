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
            if (HeadTrace.Way == 5)
            {
                CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(InvalidateIntrinsicContentSize);
            }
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
        if (_listening || HeadTrace.Way == 4)
        {
            _follower.Start(model);
        }
        else
        {
            Render();
        }
    }

    protected abstract void Render();

    // The cell left the screen.
    protected virtual void Rested()
    {
    }
}
