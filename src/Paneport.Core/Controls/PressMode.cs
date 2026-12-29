// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>How long a control holds down what it sends.</summary>
public enum PressMode
{
    /// <summary>As long as the finger is on it.</summary>
    Hold,

    /// <summary>From one touch to the next.</summary>
    Lock,

    /// <summary>Again and again while the finger is on it.</summary>
    Repeat,
}
