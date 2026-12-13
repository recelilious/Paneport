// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.Core.ViewModels;

// Words of the Steam pages that more than one page uses.
internal static class SteamTitleTexts
{
    // What a request says that ended with an exception, whose own text may hold a path.
    public const string DidNotWork = "That did not work. Try again.";

    // The question before a download is cancelled, with the size that goes with it.
    public static string CancelQuestion(long writtenBytes, bool isUpdate) =>
        isUpdate
            ? $"Cancel this update? The {LibraryText.Size(writtenBytes)} that was written is deleted. The installed game stays."
            : $"Cancel this download? The {LibraryText.Size(writtenBytes)} that was written is deleted.";

    // Why the library did not take a request: both numbers when there is not enough space. The
    // space needed is the answer's own figure, which already holds the room to spare.
    public static string Refusal(InstallAnswer answer) =>
        answer is { SpaceNeeded: { } needed, SpaceFree: { } free }
            ? $"Needs {LibraryText.Size(needed)} free, with room to spare for the game. Free now: {LibraryText.Size(free)}."
            : answer.Message ?? "The request was not accepted.";

    // What a download that is not finishing says of its progress: nothing written yet is the size
    // to come, otherwise the bytes written and the speed. Before the size is known, only a download
    // that runs is reading the list; one that waits or has stopped says nothing.
    public static string Progress(SteamDownload download)
    {
        if (download.TotalBytes is not { } total)
        {
            return download.Status == InstallStatus.Downloading ? "Reading the list of files" : string.Empty;
        }

        if (download.WrittenBytes <= 0)
        {
            return $"{LibraryText.Size(total)} to download";
        }

        var written = $"{LibraryText.Size(download.WrittenBytes)} of {LibraryText.Size(total)}";
        return download.Status == InstallStatus.Downloading && download.BytesPerSecond > 0
            ? $"{written}, {LibraryText.Speed(download.BytesPerSecond)}"
            : written;
    }
}
