// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Texts;

/// <summary>
/// The texts of the native page of a title and of the sheet that adds a program
/// (<c>docs/design/native-pages.md</c> sections 11 and 12). A sentence that another page already says comes
/// from its table.
/// </summary>
public static class TitlePageTexts
{
    /// <summary>Where an added program comes from, in the grey line under its name.</summary>
    public static string FromFile => UiLanguage.Pick("From a file", "从文件添加");

    /// <summary>What a screen reader says for the percentage on the main button.</summary>
    /// <param name="percent">How much of the download is done.</param>
    /// <returns>The text.</returns>
    public static string PercentOpensDownloads(int percent) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{percent}%. Opens Downloads."),
        string.Create(CultureInfo.InvariantCulture, $"{percent}%。打开“下载”页。"));

    /// <summary>Why an added program that holds a file of Steam's does not start.</summary>
    public static string NeedsSteam => UiLanguage.Pick(
        "This game holds a file of Steam's, and Paneport cannot tell whether it is the original. You can download the game from your Steam library and try it from there.",
        "这个游戏里有 Steam 的文件，Paneport 分不清它是不是原版。可以从你的 Steam 里下载这个游戏，再用那一份试试。");

    /// <summary>The line under the start of an added program that carries Steam's copy protection.</summary>
    public static string ProtectedCanBeTried => UiLanguage.Pick(
        "This program has Steam's copy protection and will most likely not open, but you can try.",
        "这个程序带 Steam 的防拷贝保护，多半打不开，不过可以试试。");

    /// <summary>The button of a title whose program nobody knows, which opens the menu of the programs.</summary>
    public static string ChooseProgram => UiLanguage.Pick("Choose a program", "选择程序");

    /// <summary>The line under that button.</summary>
    public static string ProgramNotKnown => UiLanguage.Pick(
        "Paneport does not know which one to start. You can change it later.",
        "Paneport 不知道该启动哪个，选错了可以再换。");

    /// <summary>What a screen reader says for the button with the three dots.</summary>
    public static string More => UiLanguage.Pick("More", "更多");

    /// <summary>The entry that removes the title.</summary>
    public static string RemoveFromPhone => UiLanguage.Pick("Remove from this iPhone", "从手机删除");

    /// <summary>The entry that cancels an update.</summary>
    public static string CancelUpdate => UiLanguage.Pick("Cancel update", "取消更新");

    /// <summary>The heading of the question before a title is removed.</summary>
    /// <param name="name">The title's name.</param>
    /// <returns>The text.</returns>
    public static string RemoveQuestion(string name) => UiLanguage.Pick(
        $"Remove \"{name}\" from this iPhone?",
        $"从手机删除“{name}”？");

    /// <summary>What goes with a title that is removed.</summary>
    public static string RemoveExplained => UiLanguage.Pick(
        "Its files are deleted, and so are saves inside its folder. Saves in the Windows files stay.",
        "它的文件会删掉，它文件夹里的存档也一起删掉。系统环境里的存档会保留。");

    /// <summary>What goes with a title that is removed and has Windows files of its own.</summary>
    public static string RemoveExplainedWithOwnFiles => UiLanguage.Pick(
        "Its files are deleted, and so are saves inside its folder. It also has Windows files of its own, about 700 MB, which can hold saves too.",
        "它的文件会删掉，它文件夹里的存档也一起删掉。它还有单独的一份系统环境，约 700 MB，里面可能也有存档。");

    /// <summary>What the export before a removal leaves out of Windows files of a title's own.</summary>
    public static string OtherSavesNotExported => UiLanguage.Pick(
        "Of its Windows files, an export takes only the user folder, the registry and the shared folders.",
        "系统环境里只会导出用户文件夹、注册表和公用文件夹。");

    /// <summary>What else goes with a title that has control presets of its own.</summary>
    public static string OwnControlPresetsGo => UiLanguage.Pick(
        "Control presets made only for it are deleted too.",
        "只给它用的操作预设也会删掉。");

    /// <summary>The end of the question about a title whose Windows files can go too.</summary>
    public static string NothingComesBack => UiLanguage.Pick("What is deleted cannot be brought back.", "删掉的找不回来。");

    /// <summary>The button that removes the title.</summary>
    public static string Remove => UiLanguage.Pick("Remove", "删除");

    /// <summary>The button that removes the title and keeps the Windows files of its own.</summary>
    public static string RemoveOnlyGame => UiLanguage.Pick("Remove only the game", "只删游戏");

    /// <summary>The button that removes the title and the Windows files of its own.</summary>
    public static string RemoveWindowsFilesToo => UiLanguage.Pick("Remove its Windows files too", "连系统环境一起删除");

    /// <summary>The heading of the question before a download is cancelled.</summary>
    public static string CancelDownloadQuestion => UiLanguage.Pick("Cancel this download?", "取消这次下载？");

    /// <summary>The heading of the question before an update is cancelled.</summary>
    public static string CancelUpdateQuestion => UiLanguage.Pick("Cancel this update?", "取消这次更新？");

    /// <summary>What goes with a download that is cancelled.</summary>
    /// <param name="size">How much was written.</param>
    /// <returns>The text.</returns>
    public static string WrittenIsDeleted(string size) => UiLanguage.Pick(
        $"The {size} that was written is deleted.",
        $"已经写入的 {size} 会删掉。");

    /// <summary>What stays when an update is cancelled.</summary>
    public static string InstalledGameStays => UiLanguage.Pick("The installed game stays.", "原来装好的游戏保留。");

    /// <summary>The button that leaves a download as it is.</summary>
    public static string KeepDownloading => UiLanguage.Pick("Keep downloading", "继续下载");

    /// <summary>The heading over the title's settings.</summary>
    public static string Settings => UiLanguage.Pick("Settings", "设定");

    /// <summary>The row of the heat preset.</summary>
    public static string FrameRateWhenHot => UiLanguage.Pick("Frame rate when hot", "发热时的帧率");

    /// <summary>The value of a game's picture that is shown as it is.</summary>
    public static string Plain => UiLanguage.Pick("Plain", "普通");

    /// <summary>The value of a game's picture that MetalFX upscales.</summary>
    public static string Sharper => UiLanguage.Pick("Sharper", "更锐利");

    /// <summary>When the sharper picture makes a difference.</summary>
    public static string SharperHelps => UiLanguage.Pick(
        "Helps when the resolution is below 100%",
        "分辨率低于 100% 时有用");

    /// <summary>The mark of a value that the player set for this title.</summary>
    public static string Own => UiLanguage.Pick("Changed", "已改");

    /// <summary>The mark of a value that comes from the title's reviewed entry.</summary>
    public static string Recommended => UiLanguage.Pick("Recommended", "推荐");

    /// <summary>The entry that takes the title's own value away.</summary>
    /// <param name="value">The value of the default.</param>
    /// <returns>The text.</returns>
    public static string UseDefault(string value) => UiLanguage.Pick($"Use the default ({value})", $"跟随默认（{value}）");

    /// <summary>The entry that takes the title's own value away when the reviewed entry has one.</summary>
    /// <param name="value">The value of the reviewed entry.</param>
    /// <returns>The text.</returns>
    public static string UseRecommended(string value) => UiLanguage.Pick(
        $"Use the recommended one ({value})",
        $"用推荐的（{value}）");

    /// <summary>The value of the heat preset while a frame rate limit makes it do nothing.</summary>
    public static string NotUsed => UiLanguage.Pick("Not used", "不起作用");

    /// <summary>Why the heat preset does nothing.</summary>
    /// <param name="rate">The frame rate limit in force.</param>
    /// <returns>The text.</returns>
    public static string RateIsFixed(int rate) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"The limit of {rate} frames also holds when the phone gets hot."),
        string.Create(CultureInfo.InvariantCulture, $"帧率上限定在 {rate}，手机变热时也按它来。"));

    /// <summary>The note under the settings when the title has none of its own.</summary>
    public static string AllFollow => UiLanguage.Pick(
        "All of them follow the defaults. Tap one to change it for this title only.",
        "现在全部跟随默认设定。点一项，可以只给它单独改。");

    /// <summary>The note under the settings when some are the title's own.</summary>
    /// <param name="count">How many are.</param>
    /// <returns>The text.</returns>
    public static string SomeAreOwn(int count) => UiLanguage.Pick(
        count == 1
            ? "1 setting is this title's own. The others follow the defaults."
            : string.Create(CultureInfo.InvariantCulture, $"{count} settings are this title's own. The others follow the defaults."),
        string.Create(CultureInfo.InvariantCulture, $"有 {count} 项是单独设定的，其他跟随默认设定。"));

    /// <summary>The note under the settings when every one is the title's own.</summary>
    public static string AllAreOwn => UiLanguage.Pick(
        "All of them are this title's own.",
        "全部都是单独设定的。");

    /// <summary>What the mark of a recommended value means.</summary>
    public static string RecommendedExplained => UiLanguage.Pick(
        "\"Recommended\" marks a value that worked in a test of this game.",
        "标“推荐”的，是这个游戏测试过好用的设定。");

    /// <summary>One sentence more of the note, where the title has its own choice of control presets.</summary>
    public static string ControlsAdjustedToo => UiLanguage.Pick(
        "The on-screen controls are adjusted for it too.",
        "屏幕按键也单独调过。");

    /// <summary>The button that takes all of the title's own values away.</summary>
    public static string UseDefaultsForAll => UiLanguage.Pick("Use the defaults for all", "全部改回默认");

    /// <summary>The heading over the program that starts and the switch of a start without Steam.</summary>
    public static string HowItStarts => UiLanguage.Pick("How it starts", "启动");

    /// <summary>The line under a Start that waits for the start of another title.</summary>
    public static string AnotherIsStarting => UiLanguage.Pick("Another game is starting.", "另一个游戏正在启动。");

    /// <summary>
    /// The line under "Sign in to Steam" for a game that starts only while the player's list has it.
    /// </summary>
    public static string SignInToTry => UiLanguage.Pick(
        "Once you are signed in and Paneport finds this game in your Steam library, you can try to start it.",
        "登录后，Paneport 在你的 Steam 里找到这个游戏，就可以试着启动它。");

    /// <summary>The line under "Try again" while that list is not there and could not be read.</summary>
    public static string ListOutOfReach => UiLanguage.Pick(
        "Paneport cannot read your Steam library right now, so this game cannot start yet. Check your connection and try again.",
        "现在读不到你的 Steam 游戏列表，所以还不能启动这个游戏。看看网络通不通，再试一次。");

    /// <summary>The switch of a Steam game that may be tried without Steam.</summary>
    public static string WithoutSteamSwitch => UiLanguage.Pick("Start it without Steam", "不通过 Steam 启动");

    /// <summary>The note under that switch while it is off.</summary>
    public static string WithoutSteamWhileOff => UiLanguage.Pick(
        "Paneport cannot run Steam's own software yet. Some games may run without it.",
        "Paneport 现在还运行不了 Steam 自己的软件，不过有些游戏没有它也许也能玩。");

    /// <summary>The note under that switch while it is on.</summary>
    public static string WithoutSteamWhileOn => UiLanguage.Pick(
        "Achievements, cloud saves and online play through Steam do not work this way.",
        "这样启动，成就、云存档和 Steam 联机都用不了。");

    /// <summary>The heading of the question before the switch turns on.</summary>
    public static string TryWithoutSteamQuestion => UiLanguage.Pick(
        "Try it without Steam?",
        "不通过 Steam，直接试试？");

    /// <summary>What the player is told before the first start without Steam.</summary>
    public static string TryWithoutSteamExplained => UiLanguage.Pick(
        "The game will look for Steam for Windows, and the Steam app on your phone does not help. Paneport changes none of its files, so it is up to the game: it may close at once, stop at a message, or miss some parts. Achievements, cloud saves and online play through Steam do not work. Save early, quit, and check that your save is still there.",
        "游戏要找的是电脑版 Steam，手机上的 Steam 应用帮不上忙。Paneport 不改动游戏文件，能不能玩看它自己：可能马上关掉、停在一条提示上，或者少些内容。成就、云存档和 Steam 联机都用不了。先存个档，再进一次看看还在不在。");

    /// <summary>The yes of that question after a tap on Start, which starts the game too.</summary>
    public static string TryIt => UiLanguage.Pick("Try it", "试试");

    /// <summary>The heading of the sheet that adds a program.</summary>
    public static string AddProgram => UiLanguage.Pick("Add a program", "添加程序");

    /// <summary>The heading over the programs of a chosen folder.</summary>
    public static string WhichStarts => UiLanguage.Pick("Which program starts", "启动哪个程序");

    /// <summary>What the row of the programs shows before one is chosen.</summary>
    public static string NotChosenYet => UiLanguage.Pick("Not chosen yet", "还没选");

    /// <summary>The hint at the program that is most likely the right one.</summary>
    public static string ProbablyThisOne => UiLanguage.Pick("Probably this one", "多半是这个");

    /// <summary>That another program can still be chosen later.</summary>
    public static string CanChangeLater => UiLanguage.Pick(
        "You can change this later on the program's page.",
        "选错了也没关系，以后可以在它的页面里改。");

    /// <summary>The row with a program's name.</summary>
    public static string Name => UiLanguage.Pick("Name", "名字");

    /// <summary>The row with the space that is free on the phone.</summary>
    public static string FreeSpace => UiLanguage.Pick("Free space", "剩余空间");

    /// <summary>The button that stops a copy.</summary>
    public static string CancelCopy => UiLanguage.Pick("Cancel the copy", "取消拷贝");

    /// <summary>The row that opens iOS's picker once more.</summary>
    public static string ChooseAnotherFolder => UiLanguage.Pick("Choose another folder", "换一个文件夹");
}
