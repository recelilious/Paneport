// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

// What a finger does with a control. A control sends only what fits it.
internal enum ControlGesture
{
    // Down and up, as on a button.
    Press,

    // To any side, as with a stick.
    Direction,

    // Up and down, as on a wheel.
    Turn,
}
