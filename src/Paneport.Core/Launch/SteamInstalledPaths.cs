// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Launch;

// The installed files and folders that a launch option can name, relative to the install folder
// with '/' between the parts, in the spelling that they have on the disk.
internal sealed record SteamInstalledPaths(IReadOnlyCollection<string> Files, IReadOnlyCollection<string> Folders);
