// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Texts;

/// <summary>The texts of the two title pages: of a game from Steam, and of a program brought in from files.</summary>
public static class TitleTexts
{
    /// <summary>The heading over a title's facts.</summary>
    public static string Identity => UiLanguage.Pick("Identity", "基本信息");

    /// <summary>Where a title comes from.</summary>
    public static string Source => UiLanguage.Pick("Source", "来源");

    /// <summary>Whether a title is on the device.</summary>
    public static string InstallState => UiLanguage.Pick("Install state", "状态");

    /// <summary>A title's size.</summary>
    public static string Size => UiLanguage.Pick("Size", "大小");

    /// <summary>How a title starts.</summary>
    public static string LaunchPath => UiLanguage.Pick("Launch path", "启动方式");

    /// <summary>How well a title runs.</summary>
    public static string Rating => UiLanguage.Pick("Rating", "兼容情况");

    /// <summary>The heading over the choice of the program.</summary>
    public static string ProgramToStart => UiLanguage.Pick("Program to start", "要启动的程序");

    /// <summary>The list of programs before a choice is made.</summary>
    public static string ChooseProgram => UiLanguage.Pick("Choose the game's program", "选择要启动的程序");

    /// <summary>The button that keeps the chosen program.</summary>
    public static string UseThisProgram => UiLanguage.Pick("Use this program", "用这个程序");

    /// <summary>The button that declares a game free of copy protection.</summary>
    public static string NoCopyProtection => UiLanguage.Pick(
        "It has no Steam copy protection",
        "它没有 Steam 防拷贝保护");

    /// <summary>The button that takes the declaration back.</summary>
    public static string TakeBack => UiLanguage.Pick("Take my declaration back", "撤回我的声明");

    /// <summary>The button that starts the game.</summary>
    public static string Play => UiLanguage.Pick("Play", "开始");

    /// <summary>The button that opens the preparation that must come before a game.</summary>
    public static string SetUpJit => UiLanguage.Pick("Set up JIT", "开始前的准备");

    /// <summary>The button that opens a game's graphics settings.</summary>
    public static string GraphicsSettings => UiLanguage.Pick("Graphics settings", "画面设定");

    /// <summary>The button that asks to remove a brought-in program.</summary>
    public static string RemoveFromLibrary => UiLanguage.Pick("Remove from the library", "从手机删除");

    /// <summary>The button that asks to remove a game.</summary>
    public static string Remove => UiLanguage.Pick("Remove", "从手机删除");

    /// <summary>The button that checks the game's files once more.</summary>
    public static string CheckAgain => UiLanguage.Pick("Check again", "重新检查");

    /// <summary>The button that downloads a game.</summary>
    public static string Install => UiLanguage.Pick("Install", "下载");

    /// <summary>The button that updates a game.</summary>
    public static string Update => UiLanguage.Pick("Update", "更新");

    /// <summary>A title's source when it comes from Steam.</summary>
    public static string SteamApp(uint appId) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Steam app {appId}"),
        string.Create(CultureInfo.InvariantCulture, $"Steam 游戏 {appId}"));

    /// <summary>A title's source when it was brought in from files.</summary>
    public static string BroughtIn => UiLanguage.Pick("Brought in without Steam", "从文件添加");

    /// <summary>The title is not on the device.</summary>
    public static string NotInstalled => UiLanguage.Pick("Not installed", "还没下载");

    /// <summary>The download waits.</summary>
    public static string Queued => UiLanguage.Pick("Queued", "排队中");

    /// <summary>The update waits.</summary>
    public static string UpdateQueued => UiLanguage.Pick("Update queued", "更新排队中");

    /// <summary>The download runs.</summary>
    public static string Downloading(int percent) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Downloading, {percent}%"),
        string.Create(CultureInfo.InvariantCulture, $"正在下载，{percent}%"));

    /// <summary>The update runs.</summary>
    public static string Updating(int percent) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Updating, {percent}%"),
        string.Create(CultureInfo.InvariantCulture, $"正在更新，{percent}%"));

    /// <summary>The download is paused.</summary>
    public static string Paused(int percent) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Paused, {percent}%"),
        string.Create(CultureInfo.InvariantCulture, $"已暂停，{percent}%"));

    /// <summary>The download stopped with a problem.</summary>
    public static string DownloadFailed => UiLanguage.Pick("Download failed", "下载出错");

    /// <summary>The update stopped with a problem.</summary>
    public static string UpdateFailed => UiLanguage.Pick("Update failed", "更新出错");

    /// <summary>The title is on the device.</summary>
    public static string Installed => UiLanguage.Pick("Installed", "已下载");

    /// <summary>An update waits to be installed.</summary>
    public static string UpdatePending => UiLanguage.Pick("Update pending", "有更新");

    /// <summary>Paneport does not start the title.</summary>
    public static string CannotStart => UiLanguage.Pick("Cannot start", "不能启动");

    /// <summary>The title's files are not checked yet.</summary>
    public static string Unclassified => UiLanguage.Pick("Not classified yet", "还没检查");

    /// <summary>The game starts without Steam's software.</summary>
    public static string Direct => UiLanguage.Pick("Direct", "直接启动");

    /// <summary>The player chose to start a game without Steam, which it may need.</summary>
    public static string WithoutSteam => UiLanguage.Pick("Without Steam", "不通过 Steam");

    /// <summary>The game starts with Steam's software.</summary>
    public static string Dock => UiLanguage.Pick("Dock", "通过 Steam");

    /// <summary>What the launch path means for a refused title.</summary>
    public static string RefusedDescription => UiLanguage.Pick(
        "Paneport does not start this title. The reason is shown below.",
        "Paneport 不会启动它。原因写在下面。");

    /// <summary>What the launch path means before the first check.</summary>
    public static string UnclassifiedDescription => UiLanguage.Pick(
        "Paneport classifies the title before its first launch.",
        "第一次启动前，Paneport 会先检查它。");

    /// <summary>What a direct start means.</summary>
    public static string DirectDescription => UiLanguage.Pick(
        "The game's program starts directly in the Wine session.",
        "游戏程序直接在 Wine 环境里启动。");

    /// <summary>What a start through Steam's software means.</summary>
    public static string DockDescription => UiLanguage.Pick(
        "The Dock host starts first and launches the game through the Steam client.",
        "先启动负责连接 Steam 的程序，再由 Steam 客户端打开游戏。");

    /// <summary>What the player is told before declaring a game free of copy protection.</summary>
    public static string Declaration => UiLanguage.Pick(
        "Files cannot show Steam's copy protection (CEG). If you got this game outside Steam and its main program has no Steam copy protection, you can say so, and Paneport starts it.",
        "从文件看不出 Steam 的防拷贝保护（CEG）。如果这个游戏不是从 Steam 得来的，它的主程序也没有 Steam 防拷贝保护，你可以声明一下，Paneport 就会启动它。");

    /// <summary>Asked before a title is removed.</summary>
    public static string RemovalQuestion => UiLanguage.Pick(
        "Remove this game from this device? Its files are deleted. Saves inside the game's folder go with it. Saves in the Windows files stay.",
        "从手机删除这个游戏？它的文件会删掉，游戏文件夹里的存档也一起删掉。系统环境里的存档会保留。");

    /// <summary>While a chosen program is checked.</summary>
    public static string CheckingProgram => UiLanguage.Pick("Checking the program.", "正在检查程序。");

    /// <summary>After the program was changed.</summary>
    public static string ProgramChanged => UiLanguage.Pick(
        "The program was changed. The game's files stay as they are.",
        "要启动的程序换好了。游戏文件没有变。");

    /// <summary>A removal that failed, with the kind of failure.</summary>
    public static string CouldNotRemove(string type) => UiLanguage.Pick(
        $"The game could not be removed ({type}).",
        $"没能删除这个游戏（{type}）。");

    /// <summary>While a title is removed with its own Windows files.</summary>
    public static string Removing => UiLanguage.Pick("Deleting the game's files.", "正在删除游戏的文件。");

    /// <summary>A removal with the Windows files, while files are being copied or exported.</summary>
    public static string FilesAreRead => UiLanguage.Pick(
        "Files are being copied or exported. Remove the game when that is done.",
        "正在复制或导出文件。等它做完，再删除这个游戏。");

    /// <summary>A removal that stopped after the title's own Windows files had gone.</summary>
    public static string OnlyWindowsFilesRemoved => UiLanguage.Pick(
        "Its Windows files were deleted, but the game could not be removed. Try again.",
        "它的系统环境已经删掉了，但没能删除这个游戏。再试一次。");

    /// <summary>After a removal.</summary>
    public static string Removed => UiLanguage.Pick(
        "The game and its files were removed.",
        "游戏和它的文件都删除了。");

    /// <summary>After the declaration was made.</summary>
    public static string DeclarationSaved => UiLanguage.Pick("Your declaration was saved.", "声明已保存。");

    /// <summary>After the declaration was taken back.</summary>
    public static string DeclarationTakenBack => UiLanguage.Pick("Your declaration was taken back.", "声明已撤回。");

    /// <summary>The rating belongs to another build.</summary>
    public static string RecordOfOtherBuild => UiLanguage.Pick(
        "The rating and the reviewed settings of this title belong to another build of the game.",
        "兼容情况和核对过的设定，是针对这个游戏另一个版本的。");

    /// <summary>The rating belongs to another program.</summary>
    public static string RecordOfOtherProgram => UiLanguage.Pick(
        "The rating and the reviewed settings of this title belong to another program than the one this device runs.",
        "兼容情况和核对过的设定是针对另一个程序的，不是这台设备运行的这个。");

    /// <summary>A game already ran in this run of the app.</summary>
    public static string SessionUsed => UiLanguage.Pick(
        "A game already ran since Paneport was opened. Close it and open it again to play.",
        "这次打开 Paneport 后已经运行过游戏。关掉 Paneport 再打开，才能继续玩。");

    /// <summary>This version downloads but does not start games.</summary>
    public static string CannotStartYet => UiLanguage.Pick(
        "This version installs Steam games. It cannot start them yet.",
        "这个版本能下载 Steam 游戏，但还不能启动。");

    /// <summary>The game must be updated first.</summary>
    public static string UpdateNeeded => UiLanguage.Pick(
        "An update is needed before this game can start.",
        "要先更新，才能开始这个游戏。");

    /// <summary>The game starts directly.</summary>
    public static string StartsDirectly => UiLanguage.Pick("Starts directly.", "可以直接启动。");

    /// <summary>The line while the game is not checked.</summary>
    public static string NotClassifiedYet => UiLanguage.Pick("Not classified yet.", "还没检查。");

    /// <summary>This version checks no games.</summary>
    public static string DoesNotClassify => UiLanguage.Pick(
        "This version of Paneport does not classify Steam games, so it does not start them.",
        "这个版本的 Paneport 不检查 Steam 游戏，所以也不启动它们。");

    /// <summary>The check could not be started.</summary>
    public static string ClassifierFailed => UiLanguage.Pick(
        "Paneport could not start its check of Steam games, so it does not start them. Close Paneport and open it again.",
        "Paneport 没能开启对 Steam 游戏的检查，所以不启动它们。关掉 Paneport 再打开。");

    /// <summary>This version starts no game.</summary>
    public static string StartsNoGames => UiLanguage.Pick(
        "This version of Paneport does not start games.",
        "这个版本的 Paneport 还不能启动游戏。");

    /// <summary>While the game's files are checked.</summary>
    public static string Checking => UiLanguage.Pick("Checking the game's files.", "正在检查游戏文件。");

    /// <summary>The kept result of the check cannot be read.</summary>
    public static string ClassificationUnreadable => UiLanguage.Pick(
        "The game's classification on this device could not be read.",
        "这台设备上保存的检查结果读不出来。");

    /// <summary>The game's files are missing.</summary>
    public static string FilesNotFound => UiLanguage.Pick("The game's files were not found.", "找不到游戏文件。");

    /// <summary>The start did not happen.</summary>
    public static string NotStarted => UiLanguage.Pick("The game did not start.", "游戏没有启动。");

    /// <summary>The button that downloads Steam's software.</summary>
    public static string DownloadSize(string size) => UiLanguage.Pick($"Download ({size})", $"下载（{size}）");

    /// <summary>How much of Steam's software has arrived.</summary>
    public static string DockProgress(string received, string total) => UiLanguage.Pick(
        $"{received} of {total}",
        $"已下载 {received}，共 {total}");

    /// <summary>A removal that did not happen.</summary>
    public static string RemovalFailed => UiLanguage.Pick(
        "The game could not be removed. Try again.",
        "没能删除这个游戏。再试一次。");

    /// <summary>A removal that left files.</summary>
    public static string RemovedPartly => UiLanguage.Pick(
        "The game was removed, but some of its files could not be deleted. Paneport tries again at its next start.",
        "游戏删除了，但有些文件没删掉。下次打开 Paneport 时会再试。");

    /// <summary>The page of a title that is gone.</summary>
    public static string NotInLibrary => UiLanguage.Pick(
        "This title is not in your library any more.",
        "书架上已经没有它了。");

    /// <summary>A size that is not known.</summary>
    public static string NotKnown => UiLanguage.Pick("Not known", "未知");

    /// <summary>While a download's files are checked.</summary>
    public static string CheckingFiles => UiLanguage.Pick("Checking the files", "正在检查文件");

    /// <summary>The best rating.</summary>
    public static string Perfect => UiLanguage.Pick("Perfect", "运行良好");

    /// <summary>A game that can be played.</summary>
    public static string Playable => UiLanguage.Pick("Playable", "能玩，有些小问题");

    /// <summary>A game that runs.</summary>
    public static string Runs => UiLanguage.Pick("Runs", "能进游戏，问题较多");

    /// <summary>A game that gets no further than its start.</summary>
    public static string Boots => UiLanguage.Pick("Boots", "能打开，进不了游戏");

    /// <summary>A game that does not work.</summary>
    public static string Broken => UiLanguage.Pick("Broken", "打不开");

    /// <summary>A game that nobody rated.</summary>
    public static string Untested => UiLanguage.Pick("Untested", "还没人试过");

    /// <summary>A request that ended with a fault.</summary>
    public static string DidNotWork => UiLanguage.Pick("That did not work. Try again.", "刚才没做成。再试一次。");

    /// <summary>Asked before an update is cancelled.</summary>
    public static string CancelUpdate(string size) => UiLanguage.Pick(
        $"Cancel this update? The {size} that was written is deleted. The installed game stays.",
        $"取消这次更新？已经写入的 {size} 会删掉。原来装好的游戏保留。");

    /// <summary>Asked before a download is cancelled.</summary>
    public static string CancelDownloadQuestion(string size) => UiLanguage.Pick(
        $"Cancel this download? The {size} that was written is deleted.",
        $"取消这次下载？已经写入的 {size} 会删掉。");

    /// <summary>Not enough space for a download.</summary>
    public static string NeedsSpace(string needed, string free) => UiLanguage.Pick(
        $"Needs {needed} free, with room to spare for the game. Free now: {free}.",
        $"需要 {needed} 空间（已经给游戏留了余量），现在只有 {free}。");

    /// <summary>A request that was refused without a reason.</summary>
    public static string RequestNotAccepted => UiLanguage.Pick("The request was not accepted.", "这个请求没有被接受。");

    /// <summary>Before a download's size is known.</summary>
    public static string ReadingFileList => UiLanguage.Pick("Reading the list of files", "正在读取文件清单");

    /// <summary>The size of a download that has written nothing.</summary>
    public static string ToDownload(string total) => UiLanguage.Pick($"{total} to download", $"要下载 {total}");

    /// <summary>How far a download is.</summary>
    public static string Written(string written, string total) => UiLanguage.Pick(
        $"{written} of {total}",
        $"已下载 {written}，共 {total}");

    /// <summary>How far and how fast a download is.</summary>
    public static string WrittenAtSpeed(string written, string speed) => UiLanguage.Pick(
        $"{written}, {speed}",
        $"{written}，速度 {speed}");
}
