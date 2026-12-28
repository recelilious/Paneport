// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.ViewModels.Shelf;

namespace Paneport.IOS.Pages;

// The row that a cell shows. The cell follows it only while it is displayed, and one row at a time.
internal sealed class RowBinding
{
    private readonly Action _draw;
    private readonly Action _rested;
    private readonly ModelFollower _follower;
    private bool _listening;

    // The second function is called when the cell leaves the screen.
    public RowBinding(Action draw, Action rested)
    {
        _draw = draw;
        _rested = rested;
        _follower = new ModelFollower(draw);
    }

    public ShelfRowViewModel? Row { get; private set; }

    public void Show(ShelfRowViewModel row)
    {
        Row = row;
        if (_listening)
        {
            _follower.Start(row);
        }
        else
        {
            _draw();
        }
    }

    public void Listen()
    {
        if (Row is { } row)
        {
            _listening = true;
            _follower.Start(row);
        }
    }

    public void Rest()
    {
        _listening = false;
        _follower.Stop();
        _rested();
    }

    public void Redraw() => _draw();
}
