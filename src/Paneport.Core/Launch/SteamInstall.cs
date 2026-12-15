// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Launch;

/// <summary>
/// An installed Steam title as its app manifest describes it (docs/design/steam-classification.md
/// section 6).
/// </summary>
/// <param name="AppId">The title's app ID.</param>
/// <param name="InstallFolder">The full path of its install folder, <c>library/steamapps/common/&lt;installdir&gt;</c>.</param>
/// <param name="Content">
/// What the installed files are: the build ID and the depot manifest IDs, in one text. Two equal
/// texts mean the same installed content.
/// </param>
public sealed record SteamInstall(uint AppId, string InstallFolder, string Content)
{
    /// <summary>Gets the installed build ID, which a session record names as the game's build; null when unknown.</summary>
    public uint? BuildId { get; init; }
}
