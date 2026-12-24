// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.Core.Heat;

/// <summary>
/// Keeps the frame rate that each title was recognised to hold by itself, so that a later session knows
/// it from its start. Nothing here fails a launch or a removal.
/// </summary>
public interface IOwnRateStore
{
    /// <summary>Reads a title's rate.</summary>
    /// <param name="id">The title.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The rate in frames per second, or 0 for none.</returns>
    Task<int> LoadAsync(TitleId id, CancellationToken cancellationToken);

    /// <summary>Keeps a title's rate. A lower rate than the one kept does not replace it.</summary>
    /// <param name="id">The title.</param>
    /// <param name="rate">A rate of <see cref="OwnRateRecognizer.Rates"/>.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    Task SaveAsync(TitleId id, int rate, CancellationToken cancellationToken);

    /// <summary>Forgets a title's rate, as when the title is removed.</summary>
    /// <param name="id">The title.</param>
    /// <param name="cancellationToken">Cancels the removal.</param>
    Task RemoveAsync(TitleId id, CancellationToken cancellationToken);
}
