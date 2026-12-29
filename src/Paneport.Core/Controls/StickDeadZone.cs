// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>Which part of a stick's way counts, in percent of it.</summary>
/// <param name="Inner">Up to where a push does not count.</param>
/// <param name="Outer">From where it counts as pushed all the way.</param>
/// <param name="Start">What the title gets as soon as a push counts, to get over a dead zone of its own.</param>
public readonly record struct StickDeadZone(int Inner, int Outer, int Start)
{
    /// <summary>Gets the dead zone that is none.</summary>
    public static StickDeadZone None { get; } = new(0, 100, 0);

    /// <summary>Gets a small one.</summary>
    public static StickDeadZone Small { get; } = new(5, 98, 0);

    /// <summary>Gets the usual one.</summary>
    public static StickDeadZone Normal { get; } = new(10, 95, 0);

    /// <summary>Gets a large one.</summary>
    public static StickDeadZone Large { get; } = new(20, 92, 0);
}
