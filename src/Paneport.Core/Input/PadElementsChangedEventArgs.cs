// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>Says which on-screen controls changed what they show.</summary>
public sealed class PadElementsChangedEventArgs : EventArgs
{
    /// <summary>Creates the arguments.</summary>
    /// <param name="elements">The controls that changed.</param>
    public PadElementsChangedEventArgs(IReadOnlyList<PadElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        Elements = elements;
    }

    /// <summary>Gets the controls that changed, so that only they are drawn again.</summary>
    public IReadOnlyList<PadElement> Elements { get; }
}
