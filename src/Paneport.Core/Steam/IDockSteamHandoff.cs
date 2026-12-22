// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// Makes room for the Dock host's Steam sign-in (C-0007 section 4): before the Dock host signs in,
/// Paneport's downloads stop and its session signs off, and when the game session ends the session
/// logs on again.
/// </summary>
/// <remarks>
/// <para>
/// The launch wiring calls <see cref="SignOffForDockAsync"/> before it starts the Dock host and
/// disposes the lease it returns when the session has ended. Signing off keeps the saved sign-in,
/// so that the resume needs no input from the user. Whether both clients can stay signed in at the
/// same time is a later device test (C-0012), and not built here.
/// </para>
/// <para>
/// Paneport.Steam implements it (<c>docs/design/steam-service.md</c> section 4);
/// <see cref="NoDockSteamHandoff"/> stands in where no Steam service runs.
/// </para>
/// </remarks>
public interface IDockSteamHandoff
{
    /// <summary>
    /// Stops every download, signs the Steam session off and keeps the saved sign-in.
    /// </summary>
    /// <param name="cancellationToken">
    /// Stops the work; whatever was done is undone, and the session logs on again where it had been
    /// signed off.
    /// </param>
    /// <returns>
    /// The lease, returned once the session is signed off. Disposing it logs on again with the saved
    /// sign-in and lets the downloads go on; disposing never throws and does nothing the second time.
    /// </returns>
    /// <exception cref="InvalidOperationException">A lease is active already: one Wine session runs per app process.</exception>
    Task<IAsyncDisposable> SignOffForDockAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Gives the saved sign-in's token to the native host (<see cref="IDockTokenChannel"/>), while a lease
    /// is active and before the session starts. S8.2.4 implements it; until then nothing is handed over,
    /// so no Dock session starts.
    /// </summary>
    /// <param name="cancellationToken">Stops reading the saved sign-in; the host then gets nothing.</param>
    /// <returns>How it ended. Nothing in it, in an exception or in the log holds the token.</returns>
    /// <exception cref="InvalidOperationException">No lease is active.</exception>
    Task<DockTokenHandover> HandTokenOverAsync(CancellationToken cancellationToken) =>
        Task.FromResult(DockTokenHandover.NoChannel);
}
