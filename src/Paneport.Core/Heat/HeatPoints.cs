// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Heat;

/// <summary>
/// The two points that a preset's curve goes through: the frame rate in the nominal thermal state and in
/// the serious one.
/// </summary>
/// <param name="Normal">The frame rate at the normal point, from <see cref="Minimum"/> to <see cref="Maximum"/>.</param>
/// <param name="High">The frame rate at the high point, from <see cref="Minimum"/> to <paramref name="Normal"/>.</param>
public readonly record struct HeatPoints(int Normal, int High)
{
    /// <summary>The lowest frame rate that a point may have, which is also the lowest cap.</summary>
    public const int Minimum = 24;

    /// <summary>The highest frame rate that a point may have.</summary>
    public const int Maximum = 120;

    /// <summary>Gets the points that Custom starts with, those of Balanced.</summary>
    public static HeatPoints Default { get; } = new(80, 40);

    /// <summary>Gets whether both points are in range and the high one is not above the normal one.</summary>
    public bool IsValid => Normal is >= Minimum and <= Maximum && High >= Minimum && High <= Normal;

    /// <summary>Sets the normal point, to which the high one gives way.</summary>
    /// <param name="rate">The frame rate; one that is out of range counts as the nearest in it.</param>
    /// <returns>The points.</returns>
    public HeatPoints WithNormal(int rate)
    {
        var normal = Math.Clamp(rate, Minimum, Maximum);
        return new(normal, Math.Min(High, normal));
    }

    /// <summary>Sets the high point, to which the normal one gives way.</summary>
    /// <param name="rate">The frame rate; one that is out of range counts as the nearest in it.</param>
    /// <returns>The points.</returns>
    public HeatPoints WithHigh(int rate)
    {
        var high = Math.Clamp(rate, Minimum, Maximum);
        return new(Math.Max(Normal, high), high);
    }
}
