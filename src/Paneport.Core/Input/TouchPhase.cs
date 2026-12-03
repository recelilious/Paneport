// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>The phase of a touch, as UIKit reports it.</summary>
public enum TouchPhase
{
    /// <summary>The finger went down.</summary>
    Began,

    /// <summary>The finger moved.</summary>
    Moved,

    /// <summary>The finger was lifted.</summary>
    Ended,

    /// <summary>The system took the touch away.</summary>
    Cancelled,
}
