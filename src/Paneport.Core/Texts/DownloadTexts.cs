// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

using Paneport.Core.Downloads;
using Paneport.Core.Library;

namespace Paneport.Core.Texts;

/// <summary>The texts of the Downloads page and of a download that does not fetch. None names a path, a key, a code or an account.</summary>
public static class DownloadTexts
{
    /// <summary>The page's heading.</summary>
    public static string Header => UiLanguage.Pick("Downloads", "下载");

    /// <summary>Said when there is no download.</summary>
    public static string Empty => UiLanguage.Pick(
        "No downloads. Open a game of your library and choose Install.",
        "没有下载任务。在书架上打开一个游戏，点“下载”。");

    /// <summary>Said when iOS does not let downloads go on.</summary>
    public static string NoBackground => UiLanguage.Pick(
        "Downloads stop when you leave Paneport. iOS did not allow them in the background.",
        "离开 Paneport 后下载会停下。iOS 没有允许它在后台下载。");

    /// <summary>The button that moves a download to the front.</summary>
    public static string DownloadNext => UiLanguage.Pick("Download next", "优先下载");

    /// <summary>Marks a row that is an update.</summary>
    public static string UpdateKind => UiLanguage.Pick("Update", "更新");

    /// <summary>The download waits for its turn.</summary>
    public static string WaitingInQueue => UiLanguage.Pick("Waiting in the queue", "排队中");

    /// <summary>The download runs.</summary>
    public static string Downloading => UiLanguage.Pick("Downloading", "正在下载");

    /// <summary>The download is paused.</summary>
    public static string Paused => UiLanguage.Pick("Paused", "已暂停");

    /// <summary>The download stopped with a problem.</summary>
    public static string Failed => UiLanguage.Pick("Failed", "出错了");

    /// <summary>The files are checked at the end.</summary>
    public static string CheckingFiles => UiLanguage.Pick("Checking the files", "正在检查文件");

    /// <summary>A stopped download without a reason.</summary>
    public static string Stopped => UiLanguage.Pick("The download stopped.", "下载停下了。");

    /// <summary>The line that iOS shows for a download in the background.</summary>
    public static string MoreWaiting(int percent, int count) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{percent}%, {count} more waiting"),
        string.Create(CultureInfo.InvariantCulture, $"{percent}%，还有 {count} 个在排队"));

    /// <summary>The download waits for Steam's servers, which do not answer.</summary>
    public static string WaitingForSteam => UiLanguage.Pick("Waiting for Steam", "正在等 Steam");

    /// <summary>The download waits for a sign-in, because none is kept any more.</summary>
    public static string SignInAgain => UiLanguage.Pick("Sign in to Steam again", "要重新登录 Steam");

    /// <summary>The same on the title's page, whose button opens the sign-in.</summary>
    public static string SignInToGoOn => UiLanguage.Pick(
        "Sign in to Steam again, and the download goes on.",
        "要重新登录 Steam，登录后会接着下载。");

    /// <summary>The same for an update.</summary>
    public static string SignInToGoOnUpdating => UiLanguage.Pick(
        "Sign in to Steam again, and the update goes on.",
        "要重新登录 Steam，登录后会接着更新。");

    /// <summary>The download waits for Wi-Fi, because the phone uses its cellular data.</summary>
    public static string WaitingForWifi => UiLanguage.Pick("Waiting for Wi-Fi", "正在等 Wi-Fi");

    /// <summary>The switch in the settings that lets downloads run on Wi-Fi only.</summary>
    public static string WifiOnly => UiLanguage.Pick("Download on Wi-Fi only", "只在 Wi-Fi 下载");

    /// <summary>What the switch does.</summary>
    public static string WifiOnlyExplained => UiLanguage.Pick(
        "On cellular data, downloads stop and keep what they have. They go on once there is Wi-Fi and Paneport is open.",
        "用蜂窝数据时，下载会先停下，已经下好的部分会留着。连上 Wi-Fi 并打开 Paneport，就会接着下。");

    /// <summary>Said under the downloads that wait for Wi-Fi: when they go on, and where the switch is.</summary>
    public static string WaitsBecauseOfTheSwitch => UiLanguage.Pick(
        $"They go on once there is Wi-Fi and Paneport is open. To use cellular data, turn off \"{WifiOnly}\" in the settings.",
        $"连上 Wi-Fi 并打开 Paneport，就会接着下。想用蜂窝数据下载，可以在设置里关掉“{WifiOnly}”。");

    /// <summary>The download waits for a connection, and nothing tries to connect any more.</summary>
    public static string NotConnected => UiLanguage.Pick("Not connected to Steam", "没连上 Steam");

    /// <summary>The same on the title's page, whose button connects once more.</summary>
    public static string TryAgainToGoOn => UiLanguage.Pick(
        "Not connected to Steam. Check your connection, then try again.",
        "没连上 Steam。看看网络通不通，再重试一次。");

    /// <summary>What a screen reader says for the button that opens the sign-in for a download.</summary>
    public static string SignInFor(string name) => UiLanguage.Pick(
        $"Sign in to Steam for the download of {name}",
        $"登录 Steam，接着下载 {name}");

    /// <summary>Nobody is signed in.</summary>
    public static string SignedOut => UiLanguage.Pick("Signed out of Steam", "已退出 Steam 登录");

    /// <summary>iOS ended the download.</summary>
    public static string StoppedByTheSystem => UiLanguage.Pick(
        "iOS stopped the download in the background",
        "iOS 在后台停掉了下载");

    /// <summary>The account may not fetch the content.</summary>
    public static string NoAccess => UiLanguage.Pick(
        "Steam gives this account no access to the content of this title.",
        "Steam 不让这个账号下载它的内容。");

    /// <summary>The data that arrived is damaged.</summary>
    public static string DamagedData => UiLanguage.Pick(
        "Steam's servers sent damaged data.",
        "Steam 服务器发来的数据有损坏。");

    /// <summary>Writing failed.</summary>
    public static string DiskError => UiLanguage.Pick("The files could not be written.", "文件没能写入。");

    /// <summary>Any other failure.</summary>
    public static string Other => UiLanguage.Pick("The download could not be finished.", "这次下载没能完成。");

    /// <summary>The device is full.</summary>
    public static string NoSpace => UiLanguage.Pick("There is not enough free space.", "剩余空间不够。");

    /// <summary>The space a download lacks, both in GB.</summary>
    public static string NotEnoughSpace(string needed, string free) => UiLanguage.Pick(
        $"There is not enough free space: {needed} GB are needed and {free} GB are free.",
        $"剩余空间不够：需要 {needed} GB，现在只有 {free} GB。");

    /// <summary>The content cannot be written.</summary>
    public static string RefusedContent => UiLanguage.Pick(
        "The content of this title cannot be written.",
        "它的内容没法写入手机。");

    /// <summary>The title's folder belongs to another title.</summary>
    public static string FolderTaken => UiLanguage.Pick(
        "Another title already uses the folder of this one.",
        "它的文件夹已经被另一个游戏占用了。");

    /// <summary>The download goes on when the app is open.</summary>
    public static string WaitingForTheApp => UiLanguage.Pick("Waits for the app to be open", "打开 Paneport 后继续");

    /// <summary>Steam has removed the content.</summary>
    public static string ContentGone => UiLanguage.Pick(
        "Steam's servers no longer have this content. Cancel the download and install the game again.",
        "Steam 服务器上已经没有这份内容了。取消下载，再重新下载游戏。");

    /// <summary>A kept list of the download is damaged.</summary>
    public static string ManifestDamaged => UiLanguage.Pick(
        "A saved manifest of this download is damaged. Cancel the download and start it again.",
        "这次下载保存的清单坏了。取消下载，再重新开始。");

    /// <summary>A file name that is not allowed.</summary>
    public static string UnsafePath => UiLanguage.Pick(
        "The content names a file in a way that is not allowed.",
        "内容里有一个文件的名字不符合要求。");

    /// <summary>One name for a file and a folder.</summary>
    public static string PathConflict => UiLanguage.Pick(
        "The content uses one name for both a file and a folder.",
        "内容里同一个名字既是文件又是文件夹。");

    /// <summary>A file's parts do not fit.</summary>
    public static string BadChunkLayout => UiLanguage.Pick(
        "The content describes the parts of a file in a way that cannot be right.",
        "内容里有一个文件的分块信息对不上。");

    /// <summary>A part that is too large.</summary>
    public static string ChunkTooLarge => UiLanguage.Pick(
        "The content has a part that is larger than allowed.",
        "内容里有一个分块超过了允许的大小。");

    /// <summary>A file name that is too long.</summary>
    public static string PathTooLong => UiLanguage.Pick(
        "The content has a file name that is too long for this device.",
        "内容里有一个文件名太长，这台设备放不下。");

    /// <summary>Content beyond what the device can handle.</summary>
    public static string TooLarge => UiLanguage.Pick(
        "The content is larger than this device can handle.",
        "内容太大，这台设备处理不了。");

    /// <summary>Downloads wait for the game to end.</summary>
    public static string WaitingForGame => UiLanguage.Pick(
        "Downloads wait while a game runs.",
        "玩游戏时下载会先暂停。");

    /// <summary>Downloads wait while the saves are exported. It stands in a row, without a full stop.</summary>
    public static string WaitingForExport => UiLanguage.Pick("Waiting until the saves are copied", "等存档拷贝完");

    /// <summary>Downloads wait while a game uses Steam.</summary>
    public static string SteamInUse => UiLanguage.Pick("A game is using Steam.", "有游戏正在使用 Steam。");

    /// <summary>The group of the downloads that wait.</summary>
    public static string GroupNext => UiLanguage.Pick("Next", "接下来");

    /// <summary>The group of the paused and failed downloads.</summary>
    public static string GroupStopped => UiLanguage.Pick("Stopped", "停下来的");

    /// <summary>The group of the known updates.</summary>
    public static string GroupUpdates => UiLanguage.Pick("Updates", "可以更新");

    /// <summary>Said under the running download when iOS lets it go on.</summary>
    public static string RunsWithoutTheApp => UiLanguage.Pick(
        "You can leave Paneport, and the download goes on. It pauses while you play.",
        "可以离开 Paneport，下载不会停。玩游戏时会先暂停。");

    /// <summary>The heading of the empty Downloads page.</summary>
    public static string NothingDownloads => UiLanguage.Pick("No downloads", "没有下载");

    /// <summary>The sentence of the empty page for a player who is signed in.</summary>
    public static string HowToDownload => UiLanguage.Pick(
        "Tap Download on the shelf or in the search, and it shows here.",
        "在书架或搜索里点“下载”，就会出现在这里。");

    /// <summary>The sentence of the empty page for a player who is not signed in.</summary>
    public static string SignInToDownload => UiLanguage.Pick(
        "Sign in to Steam to download your games.",
        "登录 Steam，就能下载你的游戏。");

    /// <summary>The button that opens the search among the titles that are not on the phone.</summary>
    public static string FindGames => UiLanguage.Pick("Find games", "找游戏");

    /// <summary>What a screen reader says for the button that pauses.</summary>
    public static string PauseOf(string name) => UiLanguage.Pick($"Pause the download of {name}", $"暂停下载 {name}");

    /// <summary>The heading of the question before a download is cancelled.</summary>
    public static string CancelDownloadOf(string name) =>
        UiLanguage.Pick($"Cancel the download of \"{name}\"?", $"取消下载“{name}”？");

    /// <summary>The heading of the question before an update is cancelled.</summary>
    public static string CancelUpdateOf(string name) =>
        UiLanguage.Pick($"Cancel the update of \"{name}\"?", $"取消更新“{name}”？");

    /// <summary>The heading of the alert after a download could not be paused, moved or cancelled.</summary>
    public static string NotChangedTitle => UiLanguage.Pick("The download was not changed", "没能改动这个下载");

    /// <summary>What a download says while it waits for the session or for Wi-Fi, or an empty text where it waits for neither.</summary>
    public static string WaitingFor(DownloadWait wait) => wait switch
    {
        DownloadWait.Connection => LibraryTexts.ConnectingToSteam,
        DownloadWait.NewTry => NotConnected,
        DownloadWait.SignIn => SignInAgain,
        DownloadWait.Wifi => WaitingForWifi,
        _ => string.Empty,
    };

    /// <summary>
    /// What a stopped download says after a restart, from the reason that its folder keeps. The
    /// exact numbers of a lack of space are not kept, so the text is the short one.
    /// </summary>
    internal static string? ForReason(DownloadStopReason reason) => reason switch
    {
        DownloadStopReason.StoppedBySystem => StoppedByTheSystem,
        DownloadStopReason.SignedOut => SignedOut,
        DownloadStopReason.NoSpace => NoSpace,
        DownloadStopReason.NoAccess => NoAccess,
        DownloadStopReason.DamagedData => DamagedData,
        DownloadStopReason.DiskError => DiskError,
        DownloadStopReason.RefusedContent => RefusedContent,
        DownloadStopReason.Other => Other,
        DownloadStopReason.ContentGone => ContentGone,
        _ => null,
    };
}
