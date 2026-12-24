// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

/// <summary>Keeps when each title was last used. Nothing here fails what asked for a change.</summary>
/// <remarks>Members may be called from any thread.</remarks>
public interface ILastUsedStore
{
    /// <summary>Raised on any thread after <see cref="Snapshot"/> changed.</summary>
    event EventHandler? Changed;

    /// <summary>Gets what is known now, without waiting; empty until the file was read.</summary>
    IReadOnlyDictionary<TitleId, LastUse> Snapshot { get; }

    /// <summary>Reads the kept times. Later calls wait for the first reading and read nothing.</summary>
    /// <param name="cancellationToken">Stops waiting; the reading itself goes on.</param>
    /// <returns>A task that completes when <see cref="Snapshot"/> holds what was kept.</returns>
    Task LoadAsync(CancellationToken cancellationToken);

    /// <summary>Records that a session of a title started now.</summary>
    /// <param name="id">The title.</param>
    /// <returns>A task that completes when the change is written, or its failure is logged.</returns>
    Task PlayedAsync(TitleId id);

    /// <summary>Records that a title came onto the phone now.</summary>
    /// <param name="id">The title.</param>
    /// <returns>A task that completes when the change is written, or its failure is logged.</returns>
    Task ArrivedAsync(TitleId id);

    /// <summary>Forgets titles.</summary>
    /// <param name="ids">The titles.</param>
    /// <returns>A task that completes when the change is written, or its failure is logged.</returns>
    Task ForgetAsync(IReadOnlyCollection<TitleId> ids);
}
