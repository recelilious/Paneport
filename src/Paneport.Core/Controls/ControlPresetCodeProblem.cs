// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>Why a text gives no preset.</summary>
public enum ControlPresetCodeProblem
{
    /// <summary>It gives one.</summary>
    None,

    /// <summary>It is longer than the app reads.</summary>
    TooLong,

    /// <summary>It holds no preset.</summary>
    NoPreset,

    /// <summary>A newer version of the app wrote it.</summary>
    Newer,

    /// <summary>A part is missing or changed.</summary>
    Damaged,

    /// <summary>It is whole, but it holds a part that the app does not know or a number outside its range.</summary>
    NotUnderstood,
}
