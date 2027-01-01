// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.Tests.Fakes;

// Made-up Steam titles, downloads and library states for the tests of the Steam pages. Their app
// IDs lie far above any that Steam has assigned, and their names are invented.
internal static class SteamSamples
{
    public const uint FirstId = 4_100_000_100;

    public static SteamTitle Owned(uint id, string name, string type = "game", long? size = null) =>
        new(id, name, type, InstallState.NotInstalled) { IsOwned = true, Size = size };

    public static SteamTitle Installed(uint id, string name, long size = 5_000_000_000) =>
        new(id, name, "game", InstallState.Installed) { IsOwned = true, IsInstalled = true, Size = size };

    public static SteamTitle WithState(SteamTitle title, InstallState state) => title with { Install = state };

    public static SteamDownload Download(uint id, string name, InstallStatus status, double progress = 0.5) =>
        new(id, name, status)
        {
            WrittenBytes = (long)(8_100_000_000 * progress),
            TotalBytes = 8_100_000_000,
            BytesPerSecond = status == InstallStatus.Downloading ? 12_400_000 : 0,
        };

    // The same download while it waits for this of the session, which it says as the queue does.
    public static SteamDownload Waiting(SteamDownload download, DownloadWait wait) =>
        download with { WaitsFor = wait, Note = DownloadTexts.WaitingFor(wait), BytesPerSecond = 0 };

    // A state that was read from Steam five minutes before the fake clock's start.
    public static SteamLibraryState State(IEnumerable<SteamTitle> titles, params SteamDownload[] downloads) =>
        new([.. titles], downloads) { SyncedAt = new DateTimeOffset(2026, 11, 15, 11, 55, 0, TimeSpan.Zero) };
}
