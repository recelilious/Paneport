// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// The hand-off of a build that has no Steam service: there is no session to sign off and no
/// downloads to stop, so the lease it returns does nothing, and no sign-in is ever saved.
/// </summary>
public sealed class NoDockSteamHandoff : IDockSteamHandoff
{
    /// <summary>Returns a lease that does nothing.</summary>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>The lease.</returns>
    public Task<IAsyncDisposable> SignOffForDockAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IAsyncDisposable>(new NoLease());

    /// <summary>Hands nothing over.</summary>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns><see cref="DockTokenHandover.NothingSaved"/>.</returns>
    public Task<DockTokenHandover> HandTokenOverAsync(CancellationToken cancellationToken) =>
        Task.FromResult(DockTokenHandover.NothingSaved);

    private sealed class NoLease : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
