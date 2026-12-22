// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Launch;

namespace Paneport.Core.Dock;

/// <summary>
/// The drive <c>L:</c> of a Dock session: a library folder that shows the session's title only, and the
/// link to it in the prefix (<c>docs/design/dock-host.md</c> section 4.2).
/// </summary>
public interface IDockLibraryDrive
{
    /// <summary>
    /// Removes the drive of every prefix and the library folder, at the app's launch, before any session
    /// can start. It never throws; what stays is logged, and the next launch of a game tries again.
    /// </summary>
    void RemoveAll();

    /// <summary>
    /// Removes the drive from one prefix, and the library folder. It never throws. The launch flow calls
    /// it before every session, a Direct one too, and after a Dock session.
    /// </summary>
    /// <param name="prefixFolder">The prefix's full path. No session runs in it.</param>
    /// <returns>True when the prefix has no such drive any more; false when one may still be there.</returns>
    bool Remove(string prefixFolder);

    /// <summary>Makes the library folder anew for a title, and the drive that shows it.</summary>
    /// <param name="prefixFolder">The prefix's full path. No session runs in it.</param>
    /// <param name="install">The title's install.</param>
    /// <exception cref="IOException">Something could not be made, or a link or another title's manifest is in the way.</exception>
    /// <exception cref="UnauthorizedAccessException">The system refused a file operation.</exception>
    void Create(string prefixFolder, SteamInstall install);
}
