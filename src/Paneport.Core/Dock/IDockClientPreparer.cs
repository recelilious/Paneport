// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>
/// Makes Valve's client ready in a prefix before each Dock session: unpacks the verified packages if
/// needed, and checks the program files against their list (<c>docs/design/dock-host.md</c>
/// section 7.2). S8.2.3 implements it.
/// </summary>
public interface IDockClientPreparer
{
    /// <summary>Unpacks the build if the prefix does not hold it, and checks its files.</summary>
    /// <param name="buildId">The build's identifier in the pin table.</param>
    /// <param name="prefixFolder">The prefix's full path. The prefix installer has made it, and no session runs in it.</param>
    /// <param name="cancellationToken">Cancels the work; the next call starts again.</param>
    /// <returns>Whether a session may start.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    Task<DockClientOutcome> PrepareAsync(string buildId, string prefixFolder, CancellationToken cancellationToken);
}
