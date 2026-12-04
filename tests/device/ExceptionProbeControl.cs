// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;

namespace Paneport.DeviceTest;

// A control with no content whose measure pass throws once it is armed, for the layout probes of the
// exception probes page. The page puts it in its own tree, so that a queued layout pass or the
// layout pass of a resize measures it. It is disarmed before it throws, so that one arming gives
// one exception. Used on the UI thread only.
internal sealed class ExceptionProbeControl : Control
{
    // How far the available width must move from where it was at arming for a resize to count.
    private const double ResizeThreshold = 0.5;

    private double _lastWidth = double.NaN;
    private bool _armedForNextPass;
    private bool _armedForResize;
    private double _widthAtArming;

    // The next layout pass that measures this control throws. The measure is invalidated, so a
    // pass is queued, which the render job of the dispatcher runs.
    public void ArmForNextLayoutPass()
    {
        _armedForNextPass = true;
        InvalidateMeasure();
    }

    // The next measure with another available width throws: the layout pass that the platform runs
    // after a resize, when the tester turns the phone. Nothing is invalidated.
    public void ArmForNextResize()
    {
        _widthAtArming = _lastWidth;
        _armedForResize = true;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = availableSize.Width;
        var resized = _armedForResize && Math.Abs(width - _widthAtArming) > ResizeThreshold;
        _lastWidth = width;
        if (_armedForNextPass || resized)
        {
            _armedForNextPass = false;
            _armedForResize = false;
            throw new ExceptionProbeException(resized ? "layout pass of a resize" : "layout pass");
        }

        return default;
    }
}
