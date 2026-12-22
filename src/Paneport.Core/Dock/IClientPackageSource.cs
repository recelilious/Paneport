// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>Where client packages come from: Valve's update server on the device, a fake in tests.</summary>
public interface IClientPackageSource
{
    /// <summary>Starts a download.</summary>
    /// <param name="address">The package's address, always absolute and https.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The bytes the server sends. The caller disposes it.</returns>
    /// <exception cref="IOException">The server cannot be reached or answers with an error.</exception>
    Task<Stream> OpenAsync(Uri address, CancellationToken cancellationToken);
}
