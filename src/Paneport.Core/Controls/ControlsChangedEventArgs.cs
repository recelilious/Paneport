// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>Names the controls that show something else now.</summary>
/// <param name="controls">Their places in the preset's list.</param>
public sealed class ControlsChangedEventArgs(IReadOnlyList<int> controls) : EventArgs
{
    /// <summary>Gets their places in the preset's list.</summary>
    public IReadOnlyList<int> Controls { get; } = controls;
}
