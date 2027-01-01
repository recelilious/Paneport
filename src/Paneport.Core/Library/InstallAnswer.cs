// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

/// <summary>The answer to a request to install, update or resume a title.</summary>
/// <param name="IsAccepted">Whether the title is in the queue now.</param>
/// <param name="Message">Why it is not, in plain words, or null.</param>
public sealed record InstallAnswer(bool IsAccepted, string? Message)
{
    /// <summary>Gets the answer to a request that was accepted.</summary>
    public static InstallAnswer Accepted { get; } = new(true, null);

    /// <summary>
    /// Gets the bytes that have to be free, the margin included, when there are not enough;
    /// otherwise null.
    /// </summary>
    public long? SpaceNeeded { get; init; }

    /// <summary>Gets the bytes that are free, when there are not enough; otherwise null.</summary>
    public long? SpaceFree { get; init; }

    /// <summary>
    /// Gets what of Steam is missing: an accepted download waits for it in the queue, and a refused request can be
    /// accepted once it is there.
    /// </summary>
    public SteamNeed Needs { get; init; }

    /// <summary>Makes the answer to a request that was refused.</summary>
    /// <param name="message">Why, in plain words.</param>
    /// <returns>The answer.</returns>
    public static InstallAnswer Refused(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return new InstallAnswer(false, message);
    }
}
