// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

/// <summary>The Steam library at one moment. It does not change; the library publishes a new one.</summary>
/// <param name="Titles">The owned and the installed titles, in no particular order.</param>
/// <param name="Downloads">The downloads in the order in which they run, then the paused and failed ones.</param>
public sealed record SteamLibraryState(IReadOnlyList<SteamTitle> Titles, IReadOnlyList<SteamDownload> Downloads)
{
    /// <summary>Gets the state of a library that holds nothing.</summary>
    public static SteamLibraryState Empty { get; } = new([], []);

    /// <summary>Gets whether the list is being read from Steam.</summary>
    public bool IsSyncing { get; init; }

    /// <summary>Gets when the list was last read from Steam, or null when it never was.</summary>
    public DateTimeOffset? SyncedAt { get; init; }

    /// <summary>Gets why the latest sync failed, in plain words, or null.</summary>
    public string? SyncProblem { get; init; }

    /// <summary>Gets what the latest sync could not read although it succeeded, in plain words, or null.</summary>
    public string? SyncGap { get; init; }

    /// <summary>Gets why all downloads wait, such as a running game, or null.</summary>
    public string? HoldReason { get; init; }

    /// <summary>
    /// Gets whether downloads go on after the user leaves the app: null until the system was asked.
    /// </summary>
    public bool? RunsInBackground { get; init; }
}
