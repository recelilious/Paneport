// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;
using Paneport.Core.Logging;
using Paneport.Core.Storage;

namespace Paneport.Core.Receiving;

/// <summary>What a <see cref="Transfer"/> needs.</summary>
internal sealed class TransferOptions
{
    /// <summary>
    /// How much of what was written last is taken again where nothing else is said.
    /// </summary>
    public const long DefaultTakenAgain = 256L * 1024 * 1024;

    /// <summary>Gets the app container's root folder.</summary>
    public required string ContainerRoot { get; init; }

    /// <summary>Gets the storage layout, whose backup mark is renewed when a list is written.</summary>
    public required StorageBootstrap Storage { get; init; }

    /// <summary>Gets what keeps the move into the Import folder apart from a launch.</summary>
    public required FileWorkGate Gate { get; init; }

    /// <summary>Gets whether a Windows session starts or runs. It is asked on a worker thread.</summary>
    public required Func<bool> GameRuns { get; init; }

    /// <summary>Gets the free space of the volume that holds a path, or null when unknown.</summary>
    public required Func<string, long?> FreeBytes { get; init; }

    /// <summary>Gets the log. No name and no path is written to it.</summary>
    public required ILog Log { get; init; }

    /// <summary>Gets how much of what was written last is taken again in the next run of the app.</summary>
    public long TakenAgain { get; init; } = DefaultTakenAgain;
}
