// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

// The parts of all controllers that move the mouse. Of several, the one that began last counts, as with fingers.
internal sealed class ControllerMouse
{
    private readonly List<(ControllerPlay Play, ControlFace Part, double X, double Y)> _movers = [];
    private bool _isMoving;

    // Zero takes the part out.
    public void Set(ControllerPlay play, ControlFace part, double x, double y)
    {
        var at = _movers.FindIndex(mover => mover.Play == play && mover.Part == part);
        if (x == 0 && y == 0)
        {
            if (at >= 0)
            {
                _movers.RemoveAt(at);
            }
        }
        else if (at >= 0)
        {
            _movers[at] = (play, part, x, y);
        }
        else
        {
            _movers.Add((play, part, x, y));
        }
    }

    public void Remove(ControllerPlay play) => _movers.RemoveAll(mover => mover.Play == play);

    // Leaves the mouse alone while no controller moves it and none did.
    public void Apply(ControlOutput output)
    {
        if (_movers.Count > 0)
        {
            _isMoving = true;
            output.Move(_movers[^1].X, _movers[^1].Y);
        }
        else if (_isMoving)
        {
            _isMoving = false;
            output.Move(0, 0);
        }
    }

    // Stops the mouse, unless what let everything go has done so.
    public void Forget(ControlOutput? output)
    {
        _movers.Clear();
        if (output is not null)
        {
            Apply(output);
        }
    }
}
