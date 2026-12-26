// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

using Paneport.Core.Downloads;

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

    /// <summary>The download waits for Steam.</summary>
    public static string WaitingForSteam => UiLanguage.Pick("Waiting for Steam", "正在等 Steam");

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

    /// <summary>Downloads wait while a game uses Steam.</summary>
    public static string SteamInUse => UiLanguage.Pick("A game is using Steam.", "有游戏正在使用 Steam。");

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
