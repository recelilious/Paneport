// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>Whether a Dock title can start now, as its page and its launch both decide it.</summary>
/// <param name="Refusal">Why it cannot, or null when it can.</param>
/// <param name="BuildId">The supported build of Valve's client, or null where the check did not get that far.</param>
/// <param name="MissingBytes">The total size of the packages that are missing.</param>
public sealed record DockReadiness(DockRefusal? Refusal, string? BuildId = null, long MissingBytes = 0)
{
    /// <summary>Gets the answer of a head that has no Dock path.</summary>
    public static DockReadiness NotSupported { get; } = new(DockRefusal.NoSupportedBuild);

    /// <summary>Gets whether the title can start.</summary>
    public bool CanStart => Refusal is null;

    /// <summary>Gets what the player reads.</summary>
    public string Text => Refusal switch
    {
        null => DockTexts.StartsWithSteam,
        DockRefusal.ThirtyBitSteam => DockTexts.ThirtyBitSteam,
        DockRefusal.ThirtyBit => DockTexts.ThirtyBit,
        DockRefusal.NoSupportedBuild => DockTexts.NoSupportedBuild,
        DockRefusal.NotSignedIn => DockTexts.NotSignedIn,
        DockRefusal.PackagesMissing => DockTexts.Offer(MissingBytes),
        _ => DockTexts.CheckFailed,
    };
}
