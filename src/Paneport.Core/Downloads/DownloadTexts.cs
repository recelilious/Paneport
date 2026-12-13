// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// The plain words that a page shows for a download that does not fetch. None of them names a
// path, a key, a code or an account.
internal static class DownloadTexts
{
    internal const string WaitingForSteam = "Waiting for Steam";
    internal const string SignedOut = "Signed out of Steam";
    internal const string StoppedByTheSystem = "iOS stopped the download in the background";
    internal const string NoAccess = "Steam gives this account no access to the content of this title.";
    internal const string DamagedData = "Steam's servers sent damaged data.";
    internal const string DiskError = "The files could not be written.";
    internal const string Other = "The download could not be finished.";
    internal const string FolderTaken = "Another title already uses the folder of this one.";
    internal const string WaitingForTheApp = "Waits for the app to be open";
    internal const string ContentGone = "Steam's servers no longer have this content. Cancel the download and install the game again.";
    internal const string ManifestDamaged = "A saved manifest of this download is damaged. Cancel the download and start it again.";

    // What a stopped download says after a restart, from the reason that its folder keeps. The
    // exact numbers of a lack of space are not kept, so the text is the short one.
    internal static string? ForReason(DownloadStopReason reason) => reason switch
    {
        DownloadStopReason.StoppedBySystem => StoppedByTheSystem,
        DownloadStopReason.SignedOut => SignedOut,
        DownloadStopReason.NoSpace => "There is not enough free space.",
        DownloadStopReason.NoAccess => NoAccess,
        DownloadStopReason.DamagedData => DamagedData,
        DownloadStopReason.DiskError => DiskError,
        DownloadStopReason.RefusedContent => "The content of this title cannot be written.",
        DownloadStopReason.Other => Other,
        DownloadStopReason.ContentGone => ContentGone,
        _ => null,
    };
}
