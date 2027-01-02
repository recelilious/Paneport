// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Display;
using Paneport.Core.Files;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;

namespace Paneport.Core.Receiving;

/// <summary>What a <see cref="FileReceiver"/> needs from the app head.</summary>
public sealed class FileReceiverOptions
{
    /// <summary>Gets the app container's root folder.</summary>
    public required string ContainerRoot { get; init; }

    /// <summary>
    /// Gets the storage layout, whose backup mark is renewed when a transfer begins.
    /// </summary>
    public required StorageBootstrap Storage { get; init; }

    /// <summary>
    /// Gets what keeps the move into the Import folder apart from a launch, the one of the app.
    /// </summary>
    public required FileWorkGate Gate { get; init; }

    /// <summary>Gets whether a Windows session starts or runs. Any thread asks it.</summary>
    public required Func<bool> GameRuns { get; init; }

    /// <summary>
    /// Gets the free space of the volume that holds a path, or null when unknown.
    /// </summary>
    public required Func<string, long?> FreeBytes { get; init; }

    /// <summary>Gets what knows the phone's address in its local network.</summary>
    public required ILocalAddressSource Address { get; init; }

    /// <summary>Gets what runs the page's looks on the UI thread.</summary>
    public required IUiDispatcher Dispatcher { get; init; }

    /// <summary>Gets the clock of the server's limits and of the page.</summary>
    public required TimeProvider Time { get; init; }

    /// <summary>Gets the log. It gets no name, path, address or code.</summary>
    public required ILog Log { get; init; }

    /// <summary>
    /// Gets what says whether the app is in front; null counts as always in front.
    /// </summary>
    public IAppPresence? Presence { get; init; }

    /// <summary>Gets what keeps the screen on while the page is open, or null.</summary>
    public KeepAwake? Awake { get; init; }

    // The ports to try, for a test; null for the server's own.
    internal IReadOnlyList<int>? Ports { get; init; }

    // How much of what was written last is sent again in the next run, for a test; null for the
    // transfer's own.
    internal long? TakenAgain { get; init; }
}
