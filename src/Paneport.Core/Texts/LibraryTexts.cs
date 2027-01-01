// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

using Paneport.Core.Library;

namespace Paneport.Core.Texts;

/// <summary>The texts of the shelf page, of the navigation bar and of the library's own answers.</summary>
public static class LibraryTexts
{
    /// <summary>The page's heading.</summary>
    public static string Header => UiLanguage.Pick("Library", "书架");

    /// <summary>The navigation bar's entry of the shelf.</summary>
    public static string NavigationLibrary => UiLanguage.Pick("Library", "书架");

    /// <summary>The navigation bar's entry of the settings.</summary>
    public static string NavigationSettings => UiLanguage.Pick("Settings", "设置");

    /// <summary>The filter that lists games.</summary>
    public static string FilterGames => UiLanguage.Pick("Games", "游戏");

    /// <summary>The filter that lists what is on the device.</summary>
    public static string FilterInstalled => UiLanguage.Pick("Installed", "手机里");

    /// <summary>The filter that lists everything.</summary>
    public static string FilterEverything => UiLanguage.Pick("Everything", "全部");

    /// <summary>The name of a title that Steam gives none.</summary>
    public static string SteamApp(uint appId) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Steam app {appId}"),
        string.Create(CultureInfo.InvariantCulture, $"Steam 游戏 {appId}"));

    /// <summary>The name for a title without a name and without a number at hand.</summary>
    public static string UnnamedSteamApp => UiLanguage.Pick("Steam app", "Steam 游戏");

    /// <summary>The name of an app that Steam gives none.</summary>
    public static string UnnamedApp(uint appId) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"App {appId}"),
        string.Create(CultureInfo.InvariantCulture, $"应用 {appId}"));

    /// <summary>The empty search box.</summary>
    public static string SearchPlaceholder => UiLanguage.Pick("Search your library", "搜索你的书架");

    /// <summary>The button that opens the sign-in.</summary>
    public static string SignInToSteam => UiLanguage.Pick("Sign in to Steam", "登录 Steam");

    /// <summary>The button that reads the library from Steam again.</summary>
    public static string Refresh => UiLanguage.Pick("Refresh", "刷新");

    /// <summary>The button that opens the page that adds a game.</summary>
    public static string AddGame => UiLanguage.Pick("Add a game", "从文件添加程序");

    /// <summary>The button that exports the record of the last session.</summary>
    public static string ExportLastSession => UiLanguage.Pick("Export the last session", "导出上次运行");

    /// <summary>Said after a run that crashed.</summary>
    public static string CrashNotice => UiLanguage.Pick(
        "The previous run of Paneport ended in a crash. Diagnostics shows what it recorded.",
        "上次运行时 Paneport 崩溃了。Diagnostics 页里记录了当时的情况。");

    /// <summary>The memory used when a session last measured it.</summary>
    public static string MemoryAtLastReading(string footprint, string limit) => UiLanguage.Pick(
        $"At the last reading Paneport used {footprint} of {limit} MB of memory.",
        $"最后一次测量时，Paneport 占用了 {footprint} MB 内存，上限是 {limit} MB。");

    /// <summary>Said after a game session that has no end.</summary>
    public static string SessionUnfinished => UiLanguage.Pick(
        "The last game session stopped without an end.",
        "上次玩的游戏没有正常结束。");

    /// <summary>Where more about that session is.</summary>
    public static string ExportHoldsMore => UiLanguage.Pick(
        "\"Export the last session\" holds more.",
        "更多内容在“导出上次运行”里。");

    /// <summary>Said of the account while Steam cannot be reached.</summary>
    public static string SteamOutOfReach => UiLanguage.Pick("Paneport cannot reach Steam.", "Paneport 连不上 Steam。");

    /// <summary>The line of a list of games while Steam cannot be reached.</summary>
    public static string CannotReachSteam => UiLanguage.Sentences(SteamOutOfReach, ListMayBeOld);

    /// <summary>The line while Paneport connects.</summary>
    public static string ConnectingToSteam => UiLanguage.Pick("Connecting to Steam", "正在连接 Steam");

    /// <summary>The line while nobody is signed in.</summary>
    public static string SignInToInstall => UiLanguage.Pick(
        "Sign in to Steam to install your games.",
        "登录 Steam 后就能下载你的游戏。");

    /// <summary>The line while the library is read.</summary>
    public static string ReadingFromSteam => UiLanguage.Pick(
        "Reading your library from Steam",
        "正在从 Steam 读取你的游戏");

    /// <summary>Said after a problem with reading the library.</summary>
    public static string ListMayBeOld => UiLanguage.Pick("The list may be out of date.", "列表可能不是最新的。");

    /// <summary>When the list was last read.</summary>
    public static string Updated(string ago) => UiLanguage.Pick($"Updated {ago}", $"{ago}更新过");

    /// <summary>The line before the library was read once.</summary>
    public static string NeverRead => UiLanguage.Pick(
        "Your library has not been read from Steam yet.",
        "还没有从 Steam 读取过你的游戏。");

    /// <summary>The line of the download that runs.</summary>
    public static string Downloading(string name, int percent) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Downloading {name}, {percent}%"),
        string.Create(CultureInfo.InvariantCulture, $"正在下载 {name}，{percent}%"));

    /// <summary>Said when search and filter leave nothing.</summary>
    public static string NoMatch => UiLanguage.Pick(
        "No title matches. Change the search or the choice above.",
        "没找到。换个词搜，或者改一下上面的选项。");

    /// <summary>Said when the account has no game to list.</summary>
    public static string NoGamesListed => UiLanguage.Pick(
        "Your Steam library has no games that Paneport lists.",
        "你的 Steam 账号里没有 Paneport 能列出的游戏。");

    /// <summary>Said on an empty shelf that can add games.</summary>
    public static string EmptySignInOrAdd => UiLanguage.Pick(
        "Your library is empty. Sign in to Steam to see your games, or add a game.",
        "书架还是空的。登录 Steam 查看你的游戏，或者从文件添加程序。");

    /// <summary>Said on an empty shelf.</summary>
    public static string EmptySignIn => UiLanguage.Pick(
        "Your library is empty. Sign in to Steam to see your games.",
        "书架还是空的。登录 Steam 查看你的游戏。");

    /// <summary>How long ago, under a minute.</summary>
    public static string JustNow => UiLanguage.Pick("just now", "刚刚");

    /// <summary>A request to install what is installed.</summary>
    public static string AlreadyInstalled => UiLanguage.Pick(
        "The title is installed and up to date.",
        "这个游戏已经下载好，也是最新版本。");

    /// <summary>The account's list does not hold the title.</summary>
    public static string NotListed => UiLanguage.Pick(
        "Steam does not list this title for the account.",
        "Steam 没有把这个游戏列在你的账号里。");

    /// <summary>Steam did not answer a question.</summary>
    public static string SteamUnavailable => UiLanguage.Pick("Steam could not be asked.", "没能向 Steam 查询。");

    /// <summary>The title's folder belongs to another title.</summary>
    public static string FolderTaken => UiLanguage.Pick(
        "Another title already uses the folder of this one.",
        "它的文件夹已经被另一个游戏占用了。");

    /// <summary>Steam names no folder to install to.</summary>
    public static string NoFolder => UiLanguage.Pick(
        "Steam gives this title no install folder, so it cannot be installed.",
        "Steam 没有给它指定安装文件夹，所以没法下载。");

    /// <summary>Steam names a folder that is not allowed.</summary>
    public static string FolderNotPlain => UiLanguage.Pick(
        "The install folder of this title has a name that is not allowed.",
        "它的安装文件夹名字不符合要求。");

    /// <summary>The account owns no Windows content of the title.</summary>
    public static string NoDepot => UiLanguage.Pick(
        "This title has no content for Windows that this account owns.",
        "这个账号名下没有它的 Windows 版内容。");

    /// <summary>A request to resume with nothing to resume.</summary>
    public static string NoDownload => UiLanguage.Pick("The title has no download to resume.", "没有可以继续的下载。");

    /// <summary>The library could not be read.</summary>
    public static string SyncFailed => UiLanguage.Pick("The library could not be read.", "没能读出游戏列表。");

    /// <summary>A removal left files.</summary>
    public static string NotAllDeleted => UiLanguage.Pick(
        "Some files of the title could not be deleted.",
        "有一些游戏文件没删掉。");

    /// <summary>A request that needs Steam while Paneport has no connection to it.</summary>
    public static string SteamNotReached => UiLanguage.Pick(
        "Paneport cannot reach Steam right now. Check your connection, or try again in a while.",
        "Paneport 现在连不上 Steam。看看网络通不通，或者过一会儿再试。");

    /// <summary>A request that needs a sign-in.</summary>
    public static string NotSignedIn => UiLanguage.Pick(
        "Paneport is signed out of Steam. Sign in first.",
        "Paneport 还没有登录 Steam。先登录。");

    /// <summary>A sign-out that kept the saved sign-in.</summary>
    public static string SignInNotDeleted => UiLanguage.Pick(
        "Paneport could not delete the saved sign-in. Sign out again.",
        "保存的登录信息没删掉。再退出登录一次。");

    /// <summary>A sign-out that kept the saved game list.</summary>
    public static string ListNotDeleted => UiLanguage.Pick(
        "Paneport could not delete the saved game list. Sign out again.",
        "保存的游戏列表没删掉。再退出登录一次。");

    /// <summary>How long ago, in whole minutes.</summary>
    public static string MinutesAgo(int count) => Ago(count, "minute", "分钟");

    /// <summary>How long ago, in whole hours.</summary>
    public static string HoursAgo(int count) => Ago(count, "hour", "小时");

    /// <summary>How long ago, in whole days.</summary>
    public static string DaysAgo(int count) => Ago(count, "day", "天");

    /// <summary>How many downloads wait.</summary>
    public static string DownloadsWaiting(int count) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{count} {Downloads(count)} waiting"),
        string.Create(CultureInfo.InvariantCulture, $"{count} 个下载在排队"));

    /// <summary>How many downloads are paused.</summary>
    public static string DownloadsPaused(int count) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{count} {Downloads(count)} paused"),
        string.Create(CultureInfo.InvariantCulture, $"{count} 个下载已暂停"));

    /// <summary>How many downloads failed.</summary>
    public static string DownloadsFailed(int count) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{count} {Downloads(count)} failed"),
        string.Create(CultureInfo.InvariantCulture, $"{count} 个下载出错了"));

    /// <summary>Apps whose information a sync could not fetch.</summary>
    public static string NotFetched(int count) => UiLanguage.Pick(
        count == 1
            ? "Steam's information for 1 app could not be fetched, so a game may be missing or out of date."
            : string.Create(
                CultureInfo.InvariantCulture,
                $"Steam's information for {count} apps could not be fetched, so games may be missing or out of date."),
        string.Create(CultureInfo.InvariantCulture, $"有 {count} 个应用的 Steam 信息没取到，列表里的游戏可能不全或过时。"));

    /// <summary>Why a title cannot be installed, from what its depots lack.</summary>
    internal static string Of(DepotChoiceProblem problem) => problem switch
    {
        DepotChoiceProblem.NoFolderName => NoFolder,
        DepotChoiceProblem.FolderNameNotPlain => FolderNotPlain,
        _ => NoDepot,
    };

    // Whether the text is one of those that a sign-out gives of its own. An exception of the file
    // system has other texts, which can hold a path.
    internal static bool IsOfSignOut(string text) => text == SignInNotDeleted || text == ListNotDeleted;

    private static string Ago(int count, string unit, string chineseUnit) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{count} {unit}{(count == 1 ? string.Empty : "s")} ago"),
        string.Create(CultureInfo.InvariantCulture, $"{count} {chineseUnit}前"));

    private static string Downloads(int count) => count == 1 ? "download" : "downloads";
}
