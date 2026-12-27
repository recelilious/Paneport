// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;

namespace Paneport.Core.Library;

/// <summary>Keeps when each title was last used. Nothing here fails what asked for a change.</summary>
/// <remarks>Members may be called from any thread.</remarks>
public interface ILastUsedStore
{
    /// <summary>Raised on any thread after <see cref="Snapshot"/> changed.</summary>
    event EventHandler? Changed;

    /// <summary>Gets what is known now, without waiting; empty until the file was read.</summary>
    IReadOnlyDictionary<TitleId, LastUse> Snapshot { get; }

    /// <summary>
    /// Gets whether the kept times could not be read. <see cref="Snapshot"/> then holds only what came since, and
    /// a title without a start in it may have been played.
    /// </summary>
    bool ReadFailed { get; }

    /// <summary>Reads the kept times. Later calls wait for the first reading and read nothing.</summary>
    /// <param name="cancellationToken">Stops waiting; the reading itself goes on.</param>
    /// <returns>A task that completes when <see cref="Snapshot"/> holds what was kept.</returns>
    Task LoadAsync(CancellationToken cancellationToken);

    /// <summary>Records that a session of a title started now.</summary>
    /// <param name="id">The title.</param>
    /// <returns>A task that completes when the change is written, or its failure is logged.</returns>
    Task PlayedAsync(TitleId id);

    /// <summary>Records that a title came onto the phone now, and forgets what <see cref="RemovedAsync"/> kept of it.</summary>
    /// <param name="id">The title.</param>
    /// <returns>A task that completes when the change is written, or its failure is logged.</returns>
    Task ArrivedAsync(TitleId id);

    /// <summary>
    /// Forgets when a program was used that is removed, and keeps the Windows files in which it ran, for the next
    /// import of the same program.
    /// </summary>
    /// <param name="id">The title.</param>
    /// <param name="prefix">Those Windows files, or null where it never ran.</param>
    /// <returns>A task that completes when the change is written, or its failure is logged.</returns>
    Task RemovedAsync(TitleId id, PrefixMode? prefix);

    /// <summary>Forgets titles.</summary>
    /// <param name="ids">The titles.</param>
    /// <returns>A task that completes when the change is written, or its failure is logged.</returns>
    Task ForgetAsync(IReadOnlyCollection<TitleId> ids);
}
