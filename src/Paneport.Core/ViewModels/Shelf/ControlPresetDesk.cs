// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The control preset that was copied, so that it can be pasted on the page of another title. There is one for the
/// app, and it is in memory only.
/// </summary>
public sealed class ControlPresetDesk
{
    /// <summary>Gets the preset as it was when it was copied, or null.</summary>
    public ControlPreset? Copied { get; internal set; }
}
