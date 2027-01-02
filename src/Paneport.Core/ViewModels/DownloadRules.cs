// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.Core.ViewModels;

// What can be done with a download in its present state, and how long it still takes.
internal static class DownloadRules
{
    public static bool CanPause(SteamDownload download) =>
        download.Status is InstallStatus.Queued or InstallStatus.Downloading && !download.IsFinishing;

    public static bool CanResume(SteamDownload download) =>
        download.Status is InstallStatus.Paused or InstallStatus.Failed;

    // The queue index is the place among the queued ones, or -1.
    public static bool CanMoveToFront(SteamDownload download, int queueIndex) =>
        download.Status == InstallStatus.Queued && queueIndex > 0;

    public static bool CanCancel(SteamDownload download) => !download.IsFinishing;

    // The missing bytes over the present speed, in whole minutes rounded up; null where there is no such time.
    public static string? TimeLeft(SteamDownload download) => download.TotalBytes is { } total
        ? TimeLeft(total - download.WrittenBytes, download.BytesPerSecond)
        : null;

    // The same for anything that arrives, such as a transfer from a computer.
    public static string? TimeLeft(long missing, long perSecond)
    {
        if (perSecond <= 0)
        {
            return null;
        }

        var seconds = Math.Max(missing, 0) / (double)perSecond;
        if (seconds < 60)
        {
            return ShelfTexts.LessThanAMinuteLeft;
        }

        var minutes = (int)Math.Min(Math.Ceiling(seconds / 60), int.MaxValue);
        var (hours, rest) = Math.DivRem(minutes, 60);
        return hours == 0 ? ShelfTexts.MinutesLeft(minutes)
            : rest == 0 ? ShelfTexts.HoursLeft(hours)
            : ShelfTexts.HoursAndMinutesLeft(hours, rest);
    }
}
