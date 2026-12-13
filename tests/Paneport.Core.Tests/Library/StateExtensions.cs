// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.Core.Tests.Library;

// Short questions about a library state, for the scenario tests. Not a test itself.
internal static class StateExtensions
{
    public static SteamTitle? TitleOf(this SteamLibraryState state, uint appId) =>
        state.Titles.FirstOrDefault(title => title.AppId == appId);

    public static SteamDownload? DownloadOf(this SteamLibraryState state, uint appId) =>
        state.Downloads.FirstOrDefault(download => download.AppId == appId);

    // Installed, and no download of the title is left: an install or an update that has finished.
    public static bool IsFinished(this SteamLibraryState state, uint appId) =>
        state.TitleOf(appId) is { IsInstalled: true } && state.DownloadOf(appId) is null;

    public static bool IsStatus(this SteamLibraryState state, uint appId, InstallStatus status) =>
        state.DownloadOf(appId)?.Status == status;
}
