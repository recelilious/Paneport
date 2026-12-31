// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Texts;

/// <summary>Why a game does not start, what happens while it starts and runs, and how it ended.</summary>
public static class LaunchTexts
{
    /// <summary>The files were not checked.</summary>
    public static string NotClassifiedFiles => UiLanguage.Pick(
        "Paneport has not classified this game's files.",
        "Paneport 还没检查过这个游戏的文件。");

    /// <summary>The record field steamApi.</summary>
    public static string SteamApiTrue => UiLanguage.Pick(
        "steamApi is true: the game's files hold or import the Steam API, or this could not be ruled out.",
        "steamApi 为 true：游戏文件里带有或引用了 Steam API，或者没法排除这一点。");

    /// <summary>The record field steamStub.</summary>
    public static string SteamStubTrue => UiLanguage.Pick(
        "steamStub is true: the main program carries a wrapper, or this could not be ruled out.",
        "steamStub 为 true：主程序套了一层外壳，或者没法排除这一点。");

    /// <summary>The record field ceg is yes.</summary>
    public static string CegYes => UiLanguage.Pick(
        "ceg is yes: the game uses Steam's copy protection.",
        "ceg 为 yes：游戏使用了 Steam 的防拷贝保护。");

    /// <summary>The record field ceg is unknown.</summary>
    public static string CegUnknown => UiLanguage.Pick(
        "ceg is unknown: files cannot show Steam's copy protection (CEG).",
        "ceg 为 unknown：从文件看不出 Steam 的防拷贝保护（CEG）。");

    /// <summary>No program is chosen.</summary>
    public static string NoProgram => UiLanguage.Pick(
        "No program is chosen for this game.",
        "这个游戏还没有选定要启动的程序。");

    /// <summary>The record is for another build.</summary>
    public static string RecordOfOtherBuild => UiLanguage.Pick(
        "The reviewed record is for another build of this game, so its classification does not count.",
        "核对记录针对的是这个游戏的另一个版本，所以里面的检查结果不算数。");

    /// <summary>Not downloaded, or not whole.</summary>
    public static string NotInstalled => UiLanguage.Pick(
        "Not installed, or a download of it is not finished.",
        "还没下载，或者还没下载完。");

    /// <summary>An update must come first.</summary>
    public static string UpdatePending => UiLanguage.Pick(
        "An update is pending, so the game does not start.",
        "有更新还没装，游戏不启动。");

    /// <summary>The folder could not be read.</summary>
    public static string FilesUnreadable => UiLanguage.Pick(
        "The game's folder could not be read.",
        "没能读取游戏文件夹。");

    /// <summary>The files are not checked yet.</summary>
    public static string NotClassifiedFilesYet => UiLanguage.Pick(
        "Paneport has not classified this game's files yet.",
        "Paneport 还没检查过这个游戏的文件。");

    /// <summary>Kept settings from another version.</summary>
    public static string DeviceEntryRejected => UiLanguage.Pick(
        "This game's settings on this device come from another version of Paneport and cannot be read, so its classification is not kept.",
        "这台设备上这个游戏的设定来自另一个版本的 Paneport，读不出来，所以之前的检查结果没有保留。");

    /// <summary>The Steam API was found.</summary>
    public static string SteamApiFound => UiLanguage.Pick(
        "The Steam API is in the game's files, or a check of them could not rule it out.",
        "游戏文件里有 Steam API，或者检查没法排除。");

    /// <summary>The Steam API could not be ruled out.</summary>
    public static string SteamApiNotRuledOut => UiLanguage.Pick(
        "The Steam API could not be ruled out: a file could not be read, a link was not followed, or a program's imports could not be followed.",
        "没法排除 Steam API：有文件读不出来、有链接没有跟进去，或者有程序引用的库追查不下去。");

    /// <summary>A SteamStub wrapper was found.</summary>
    public static string SteamStubFound => UiLanguage.Pick(
        "A program of the game carries a SteamStub wrapper, or a check could not rule one out.",
        "游戏里有程序套了 SteamStub 外壳，或者检查没法排除。");

    /// <summary>A SteamStub wrapper could not be ruled out.</summary>
    public static string SteamStubNotRuledOut => UiLanguage.Pick(
        "A SteamStub wrapper on a program of the game could not be ruled out.",
        "没法排除这个游戏的某个程序套了 SteamStub 外壳。");

    /// <summary>The game uses CEG.</summary>
    public static string UsesCeg => UiLanguage.Pick(
        "The game uses Steam's Custom Executable Generation (CEG).",
        "这个游戏使用了 Steam 的 CEG（定制可执行文件）。");

    /// <summary>No record says the game is free of CEG.</summary>
    public static string CegNotRecorded => UiLanguage.Pick(
        "No reviewed record says that the game has no CEG, which files cannot show.",
        "没有核对记录说明这个游戏不带 CEG，而这从文件是看不出来的。");

    /// <summary>Steam's data does not rule CEG out.</summary>
    public static string CegNotRuledOutBySteam => UiLanguage.Pick(
        "What Steam says of this game does not rule out CEG.",
        "Steam 给的这个游戏的资料没法排除 CEG。");

    /// <summary>Steam's launch options leave no program.</summary>
    public static string NoProgramFromSteam => UiLanguage.Pick(
        "Steam's launch options do not leave one program to start.",
        "从 Steam 的启动项里认不准该启动哪个程序。");

    /// <summary>What Steam says of the game was not kept.</summary>
    public static string NoSteamFacts => UiLanguage.Pick(
        "What Steam says of this game is not kept on this iPhone.",
        "这台 iPhone 上没有留下 Steam 给的这个游戏的资料。");

    /// <summary>The page's line where no program is known.</summary>
    public static string NoKnownProgram => UiLanguage.Pick(
        "Paneport does not know which program starts this game, so it cannot start it yet.",
        "Paneport 还不知道该启动这个游戏的哪个程序，所以启动不了它。");

    /// <summary>The page's line where only the Steam files stand in the way of a start.</summary>
    public static string CanBeTriedWithoutSteam => UiLanguage.Pick(
        "This game may need Steam. You can try it without.",
        "这个游戏可能要靠 Steam，不过可以直接试试。");

    /// <summary>The page's line where a game that has Steam's copy protection may be tried.</summary>
    public static string ProtectedCanBeTried => UiLanguage.Pick(
        "This game has Steam's copy protection. Without Steam it will most likely not open, but you can try.",
        "这个游戏带 Steam 的防拷贝保护，不通过 Steam 多半打不开，不过可以试试。");

    /// <summary>The page's line where such a protection could not be ruled out.</summary>
    public static string MaybeProtectedCanBeTried => UiLanguage.Pick(
        "Paneport cannot tell whether this game has Steam's copy protection. You can try it.",
        "没法确定这个游戏带不带 Steam 的防拷贝保护，可以直接试试。");

    /// <summary>The first sentence of the question before a protected game is tried.</summary>
    public static string ProtectedQuestion => UiLanguage.Pick(
        "It has Steam's copy protection and will most likely not open.",
        "它带 Steam 的防拷贝保护，多半打不开。");

    /// <summary>The same where a protection could not be ruled out.</summary>
    public static string MaybeProtectedQuestion => UiLanguage.Pick(
        "It may have Steam's copy protection, so it may not open.",
        "它可能带 Steam 的防拷贝保护，不一定打得开。");

    /// <summary>
    /// A protected game that was started without Steam ended soon, and no other cause is known. It
    /// is a guess and says so.
    /// </summary>
    public static string ProtectionMayHaveStopped => UiLanguage.Pick(
        "This start was without Steam. The game's copy protection may have stopped it.",
        "这次没有通过 Steam 启动，可能是游戏的防拷贝保护拦住了。");

    /// <summary>What follows where the game has another program to choose.</summary>
    public static string ChooseAnotherProgram => UiLanguage.Pick(
        "You can also choose another program on the game's page.",
        "也可以在游戏页面换一个程序试试。");

    /// <summary>A start without Steam of a game that the account's list does not hold.</summary>
    public static string NotInSteamLibrary => UiLanguage.Pick(
        "Paneport does not find this game in your Steam library, so it cannot start now. Sign in to Steam, go online, and open this page again.",
        "在你的 Steam 里没找到这个游戏，所以现在不能启动。先登录 Steam、连上网，再打开这一页看看。");

    /// <summary>A start without Steam over program files that are not as Steam sent them.</summary>
    /// <param name="file">The file that stands in the way, relative to the game's folder.</param>
    /// <returns>The line, which names the file.</returns>
    public static string FolderNotAsSent(string file) => UiLanguage.Pick(
        $"The game's folder is not as Steam sent it (“{file}”). Remove what was added, or remove the game and download it again.",
        $"游戏文件夹和 Steam 下载来的不一样（“{file}”）。把加进去的文件删掉，或者把游戏删了重新下载。");

    /// <summary>The same where no one file can be named.</summary>
    public static string FolderNotAsSentUnnamed => UiLanguage.Pick(
        "The game's folder is not as Steam sent it. Remove what was added, or remove the game and download it again.",
        "游戏文件夹和 Steam 下载来的不一样。把加进去的文件删掉，或者把游戏删了重新下载。");

    /// <summary>The device starts another program.</summary>
    public static string OtherProgram => UiLanguage.Pick(
        "The device starts another program than the reviewed one, so the reviewed values do not count.",
        "这台设备启动的不是核对过的那个程序，所以核对过的设定不算数。");

    /// <summary>The game needs Steam's software.</summary>
    public static string NeedsSteamSoftware => UiLanguage.Pick(
        "The game needs Steam's own software to run.",
        "这个游戏要靠 Steam 自己的软件才能运行。");

    /// <summary>The game does not start without Steam's software.</summary>
    public static string NotDirect => UiLanguage.Pick("This game does not start directly.", "这个游戏不能直接启动。");

    /// <summary>The folder is gone.</summary>
    public static string FolderMissing => UiLanguage.Pick("The game's folder is missing.", "游戏文件夹不见了。");

    /// <summary>The program is gone.</summary>
    public static string ProgramMissing => UiLanguage.Pick(
        "The game's program is missing from its folder.",
        "游戏文件夹里找不到游戏程序。");

    /// <summary>The device's arguments differ from the reviewed ones.</summary>
    public static string ArgumentsNotReviewed => UiLanguage.Pick(
        "The program's arguments or working directory on this device are not the reviewed ones.",
        "这台设备上的启动参数或工作目录和核对过的不一样。");

    /// <summary>The settings name a Steam variable.</summary>
    public static string SteamVariable => UiLanguage.Pick(
        "This game's settings name a Steam variable, which Paneport never sets.",
        "这个游戏的设定里指定了一个 Steam 变量，Paneport 从不设置这类变量。");

    /// <summary>A program for another processor.</summary>
    public static string ArchitectureNotRun => UiLanguage.Pick(
        "The program's architecture is not one that Paneport runs.",
        "Paneport 运行不了这种架构的程序。");

    /// <summary>The folder to start in is not there.</summary>
    public static string StartFolderMissing => UiLanguage.Pick(
        "This game's settings name a folder to start in that is not among its files.",
        "这个游戏的设定指定从某个文件夹启动，可游戏文件里没有它。");

    /// <summary>A setting that this version does not know.</summary>
    public static string UnknownTranslatorOption => UiLanguage.Pick(
        "This game's settings hold a translator option that this version of Paneport does not know.",
        "这个游戏的设定里有一个翻译器选项，这个版本的 Paneport 不认识。");

    /// <summary>The game needs more memory than iOS allows.</summary>
    public static string DoesNotFit(double needs, double limit) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"This game does not fit in memory: it needs about {needs:0.0} GB, and iOS lets Paneport use {limit:0.0} GB. Paneport did not start it, because iOS would close it while you play."),
        string.Create(CultureInfo.InvariantCulture, $"内存不够：这个游戏大约需要 {needs:0.0} GB，而 iOS 只让 Paneport 用 {limit:0.0} GB。就算启动了，玩到一半也会被 iOS 关掉，所以 Paneport 没有启动它。"));

    /// <summary>The memory limit is far below the expected one.</summary>
    public static string LimitTooLow => UiLanguage.Pick(
        "This is less than Paneport should get. Most likely its permission to use more memory was lost when it was installed. Install Paneport again in another way.",
        "这比 Paneport 应该拿到的少。多半是安装时丢了使用更多内存的权限，换个安装方式重新装一次。");

    /// <summary>Game Mode would give enough.</summary>
    public static string TurnOnGameMode => UiLanguage.Pick(
        "iOS allows more while Game Mode is on: turn Game Mode on in Control Center, then start the game again.",
        "打开游戏模式时，iOS 给得更多：在控制中心打开游戏模式，再开始游戏。");

    /// <summary>Other apps do not count.</summary>
    public static string ClosingAppsDoesNotHelp => UiLanguage.Pick(
        "Closing other apps does not change this.",
        "关掉别的应用也没有用。");

    /// <summary>The game needs a file that is not there.</summary>
    public static string MissingLibrary(string name) => UiLanguage.Pick(
        $"The game needs a file that was not found: {name}. Check that the game's folder is complete. It can also be a part of Windows that Paneport does not have.",
        $"游戏需要的一个文件没找到：{name}。检查一下游戏文件夹是否完整。它也可能是 Paneport 没有的 Windows 组件。");

    /// <summary>The game's place in memory was taken.</summary>
    public static string TakenBase => UiLanguage.Pick(
        "Paneport could not load the game at the place in memory that it needs. Close Paneport in the app switcher, open it again and start the game once more.",
        "游戏需要的内存位置被占了，没能载入。在应用切换器里关掉 Paneport，再打开，重新开始游戏。");

    /// <summary>The game needs .NET.</summary>
    public static string NeedsDotNet => UiLanguage.Pick(
        "The game needs .NET, which Paneport does not have. You cannot add it to Paneport yourself.",
        "这个游戏需要 .NET，Paneport 里没有，你也没法自己装进去。");

    /// <summary>The game asked for a part of Windows that is missing.</summary>
    public static string MissingFunction(string name) => UiLanguage.Pick(
        $"The game asked for a part of Windows that Paneport does not have: {name}. No setting adds it. The export of the last session helps to report it.",
        $"游戏用到了 Paneport 没有的 Windows 功能：{name}。改设定也补不上。反馈问题时，带上导出的上次运行记录。");

    /// <summary>What to do after a crash.</summary>
    public static string Crashed => UiLanguage.Pick(
        "You can close Paneport, open it again and try once more. If it happens again, the export of the last session helps to report it.",
        "可以关掉 Paneport，再打开试一次。如果还是这样，反馈问题时带上导出的上次运行记录。");

    /// <summary>The export exists but cannot be shared.</summary>
    public static string ExportNotShared => UiLanguage.Pick(
        "The export was written, but this build cannot share it.",
        "记录导出好了，但这个版本没法分享它。");

    /// <summary>There is no session yet.</summary>
    public static string NoSessionRecorded => UiLanguage.Pick(
        "No session has been recorded yet. The export holds the app's log. Read it before you send it anywhere.",
        "还没有运行记录，导出的是应用日志。发给别人之前先看一遍。");

    /// <summary>The export is ready.</summary>
    public static string ExportReady => UiLanguage.Pick(
        "The export of the last session is ready. Read it before you send it anywhere.",
        "上次运行的记录导出好了。发给别人之前先看一遍。");

    /// <summary>The saved account name, which an export leaves out, could not be read.</summary>
    public static string ExportNameUnreadable => UiLanguage.Pick(
        "The report could not be made. Paneport cannot read the account name that it takes out first. Try again later.",
        "没能生成报告：要先去掉的账户名读不出来。请过一会儿再试。");

    /// <summary>The export failed.</summary>
    public static string ExportFailed(string type) => UiLanguage.Pick(
        $"The export failed ({type}).",
        $"没能导出（{type}）。");

    /// <summary>This build holds no Windows runtime.</summary>
    public static string NoWindowsRuntime => UiLanguage.Pick(
        "This build has no Windows runtime, so no game can run in it.",
        "这个版本里没有 Windows 运行环境，运行不了任何游戏。");

    /// <summary>A program stayed behind after a session.</summary>
    public static string LeftBehind => UiLanguage.Pick(
        "A program of this game did not end cleanly. Restarting Paneport frees its memory.",
        "这个游戏有一个程序没有正常结束。重启 Paneport 可以释放它占的内存。");

    /// <summary>The player stopped the game.</summary>
    public static string Quit => UiLanguage.Pick("The game was quit.", "游戏已退出。");

    /// <summary>While the game is asked to close.</summary>
    public static string AskingToClose => UiLanguage.Pick("Asking the game to close.", "正在让游戏关闭。");

    /// <summary>The game ended without a picture.</summary>
    public static string NoPicture => UiLanguage.Pick(
        "The game ended. Paneport did not see a picture from it.",
        "游戏结束了。Paneport 没有看到它显示过画面。");

    /// <summary>The first step of a start.</summary>
    public static string CheckingGame => UiLanguage.Pick("Checking the game.", "正在检查游戏。");

    /// <summary>A start that ended with a fault.</summary>
    public static string CouldNotStart(string type) => UiLanguage.Pick(
        $"The game could not start ({type}).",
        $"游戏没能启动（{type}）。");

    /// <summary>This build starts no Steam game.</summary>
    public static string CannotStartSteamGames => UiLanguage.Pick(
        "This build of Paneport cannot start Steam games.",
        "这个版本的 Paneport 不能启动 Steam 游戏。");

    /// <summary>The preparation was not done.</summary>
    public static string EnableJitFirst => UiLanguage.Pick(
        "Finish getting ready, then start the game.",
        "先做完开始前的准备，再开始游戏。");

    /// <summary>The preparation gave too little memory for code.</summary>
    public static string PoolTooSmall => UiLanguage.Pick(
        "Paneport got less memory ready than this game needs. Close Paneport, open it again, then start this game first.",
        "这次准备时拿到的内存不够这个游戏用。关掉 Paneport 再打开，然后先开始这个游戏。");

    /// <summary>While the Windows files are made.</summary>
    public static string PreparingWindowsFiles => UiLanguage.Pick("Preparing the Windows files.", "正在准备系统环境。");

    /// <summary>This build cannot make the Windows files.</summary>
    public static string NoWindowsTemplate => UiLanguage.Pick(
        "This build has no Windows files to make a prefix from.",
        "这个版本里没有用来建立系统环境的 Windows 文件。");

    /// <summary>The Windows files could not be made.</summary>
    public static string WindowsFilesNotPrepared(string reason) => UiLanguage.Pick(
        $"The Windows files could not be prepared: {reason}",
        $"系统环境没能准备好（{reason}）。");

    /// <summary>While the Windows session starts.</summary>
    public static string StartingWindows => UiLanguage.Pick("Starting the Windows session.", "正在启动 Windows。");

    /// <summary>The host found the preparation unfinished although it had looked done, which a relaunch cures.</summary>
    public static string JitNotReady => UiLanguage.Pick(
        "Getting ready did not work. Close Paneport, open it again, then start the game.",
        "准备没有成功。关掉 Paneport 再打开，重新开始游戏。");

    /// <summary>A session already ran.</summary>
    public static string SessionAlreadyRan => UiLanguage.Pick(
        "A session has already run since Paneport was opened.",
        "这次打开 Paneport 后已经运行过一次了。");

    /// <summary>The Windows session did not start.</summary>
    public static string WindowsCouldNotStart(string status) => UiLanguage.Pick(
        $"The Windows session could not start ({status}).",
        $"Windows 没能启动（{status}）。");

    /// <summary>While the game's program starts.</summary>
    public static string StartingGame => UiLanguage.Pick("Starting the game.", "正在启动游戏。");

    /// <summary>The program ended while starting.</summary>
    public static string ProgramExitedAtStart(string code) => UiLanguage.Pick(
        $"The game's program could not start (exit code {code}).",
        $"游戏程序没能启动（退出代码 {code}）。");

    /// <summary>The program could not be launched.</summary>
    public static string ProgramNotStarted(string status) => UiLanguage.Pick(
        $"The game's program could not start ({status}).",
        $"游戏程序没能启动（{status}）。");

    /// <summary>The Windows session ended with a problem.</summary>
    public static string WindowsEndedWithStatus(long status) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"The Windows session ended with status {status}."),
        string.Create(CultureInfo.InvariantCulture, $"Windows 已结束，状态是 {status}。"));

    /// <summary>The Windows session ended.</summary>
    public static string WindowsEnded => UiLanguage.Pick("The Windows session ended.", "Windows 已结束。");

    /// <summary>The game ended well.</summary>
    public static string GameEnded => UiLanguage.Pick("The game ended.", "游戏结束了。");

    /// <summary>The game crashed.</summary>
    public static string GameCrashed(string code) => UiLanguage.Pick(
        $"The game crashed (exit code {code}).",
        $"游戏崩溃了（退出代码 {code}）。");

    /// <summary>The game stopped with an unusual code.</summary>
    public static string GameStopped(string code) => UiLanguage.Pick(
        $"The game stopped with exit code {code}.",
        $"游戏异常停止，退出代码 {code}。");

    /// <summary>The game ended with a code.</summary>
    public static string GameEndedWithCode(string code) => UiLanguage.Pick(
        $"The game ended with exit code {code}.",
        $"游戏结束了，退出代码 {code}。");

    /// <summary>A character of a pasted text that no key makes.</summary>
    public static string UnknownCharacter => UiLanguage.Pick(
        "Only letters, digits and signs of a US keyboard can be pasted.",
        "只能粘贴英文字母、数字和键盘上的符号。");

    /// <summary>There is no text to paste.</summary>
    public static string NothingToPaste => UiLanguage.Pick("There is no text to paste.", "剪贴板里没有文字。");

    /// <summary>Too much text at once.</summary>
    public static string TooMuchText => UiLanguage.Pick(
        "That was too much text at once. Type it in smaller parts.",
        "一次输入的文字太多了。分几次输入。");
}
