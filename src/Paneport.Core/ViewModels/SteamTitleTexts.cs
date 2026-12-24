// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.Core.ViewModels;

// Words of the Steam pages that more than one page uses, put together from the table's.
internal static class SteamTitleTexts
{
    // What a request says that ended with an exception, whose own text may hold a path.
    public static string DidNotWork => TitleTexts.DidNotWork;

    // The question before a download is cancelled, with the size that goes with it.
    public static string CancelQuestion(long writtenBytes, bool isUpdate) =>
        isUpdate
            ? TitleTexts.CancelUpdate(LibraryText.Size(writtenBytes))
            : TitleTexts.CancelDownloadQuestion(LibraryText.Size(writtenBytes));

    // Why the library did not take a request: both numbers when there is not enough space. The
    // space needed is the answer's own figure, which already holds the room to spare.
    public static string Refusal(InstallAnswer answer) =>
        answer is { SpaceNeeded: { } needed, SpaceFree: { } free }
            ? TitleTexts.NeedsSpace(LibraryText.Size(needed), LibraryText.Size(free))
            : answer.Message ?? TitleTexts.RequestNotAccepted;

    // What a download that is not finishing says of its progress: nothing written yet is the size
    // to come, otherwise the bytes written and the speed. Before the size is known, only a download
    // that runs is reading the list; one that waits or has stopped says nothing.
    public static string Progress(SteamDownload download)
    {
        if (download.TotalBytes is not { } total)
        {
            return download.Status == InstallStatus.Downloading ? TitleTexts.ReadingFileList : string.Empty;
        }

        if (download.WrittenBytes <= 0)
        {
            return TitleTexts.ToDownload(LibraryText.Size(total));
        }

        var written = TitleTexts.Written(LibraryText.Size(download.WrittenBytes), LibraryText.Size(total));
        return download.Status == InstallStatus.Downloading && download.BytesPerSecond > 0
            ? TitleTexts.WrittenAtSpeed(written, LibraryText.Speed(download.BytesPerSecond))
            : written;
    }
}
