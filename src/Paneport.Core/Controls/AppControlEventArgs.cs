// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>Says what a control asks of the app.</summary>
/// <param name="control">What it is.</param>
public sealed class AppControlEventArgs(AppControl control) : EventArgs
{
    /// <summary>Gets what it is.</summary>
    public AppControl Control { get; } = control;
}
