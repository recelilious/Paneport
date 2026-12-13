// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>The phase of a touch: the <c>PP_TOUCH_</c> values of <c>paneport/input.h</c>.</summary>
public enum HostTouchPhase : uint
{
    /// <summary>The finger touched the view (<c>PP_TOUCH_BEGAN</c>).</summary>
    Began = 1,

    /// <summary>The finger moved (<c>PP_TOUCH_MOVED</c>).</summary>
    Moved = 2,

    /// <summary>The finger lifted (<c>PP_TOUCH_ENDED</c>).</summary>
    Ended = 3,

    /// <summary>The system cancelled the touch (<c>PP_TOUCH_CANCELLED</c>).</summary>
    Cancelled = 4,
}
