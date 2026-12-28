// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Covers;

/// <summary>Where the files of covers come from.</summary>
public interface ICoverSource
{
    /// <summary>Loads one file.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <param name="file">The file's name, which <see cref="CoverFile.IsName"/> takes.</param>
    /// <param name="limit">The most bytes that the file may have.</param>
    /// <param name="cancellationToken">Ends the load.</param>
    /// <returns>The file's bytes, or null when there is no such file.</returns>
    /// <exception cref="IOException">The file could not be loaded, or is larger than the limit.</exception>
    Task<byte[]?> LoadAsync(uint appId, string file, int limit, CancellationToken cancellationToken);
}
