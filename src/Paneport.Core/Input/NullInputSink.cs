// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>A sink that discards everything, for a build without a host.</summary>
public sealed class NullInputSink : IInputSink
{
    /// <summary>Gets the one instance.</summary>
    public static NullInputSink Instance { get; } = new();

    /// <inheritdoc/>
    public void Submit(ReadOnlySpan<InputEvent> events)
    {
    }
}
