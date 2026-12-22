// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>
/// Unpacks a candidate build, whose library and file list no pin names yet, for the first try of the
/// device test flavor (<c>docs/design/dock-host.md</c> section 10). The installer of S8.2.3 goes behind it.
/// </summary>
public interface IDockTryUnpacker
{
    /// <summary>Checks the packages against the candidate once more, unpacks them and checks the files.</summary>
    /// <param name="build">The candidate. Its packages are on storage.</param>
    /// <param name="prefixFolder">The prefix's full path. The prefix installer has made it, and no session runs in it.</param>
    /// <param name="cancellationToken">Cancels the work; the next call starts again.</param>
    /// <returns>The unpacked client, or why there is none.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    Task<DockTryUnpacking> UnpackAsync(ClientBuildPin build, string prefixFolder, CancellationToken cancellationToken);
}
