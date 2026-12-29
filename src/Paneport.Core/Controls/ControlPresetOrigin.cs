// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>Where a control preset comes from.</summary>
public enum ControlPresetOrigin
{
    /// <summary>The app ships it.</summary>
    Shipped,

    /// <summary>It belongs to one title alone.</summary>
    Title,

    /// <summary>All titles share it.</summary>
    Shared,
}
