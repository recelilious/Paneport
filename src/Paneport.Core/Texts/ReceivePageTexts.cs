// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Texts;

/// <summary>
/// The texts of the page with which a computer's browser sends files to the app. The page's script
/// fills in <c>{have}</c>, <c>{total}</c>, <c>{name}</c>, <c>{size}</c>, <c>{left}</c> and
/// <c>{count}</c>.
/// </summary>
public static class ReceivePageTexts
{
    /// <summary>The heading of the page and the title of its tab.</summary>
    public static string Title => UiLanguage.Pick("Send a game to your phone", "把游戏传到手机");

    /// <summary>Over the field of the code.</summary>
    public static string EnterCode => UiLanguage.Pick("Type the code that the phone shows", "输入手机上显示的配对码");

    /// <summary>The button that sends the code.</summary>
    public static string Connect => UiLanguage.Pick("Connect", "连接");

    /// <summary>The phone refused the code.</summary>
    public static string WrongCode => UiLanguage.Pick(
        "That code is wrong. Tries left: {left}.", "配对码不对，还能试 {left} 次。");

    /// <summary>Another browser has the session.</summary>
    public static string Busy => UiLanguage.Pick(
        "Another computer is connected. To use this one, tap \"New code\" on the phone.",
        "另一台电脑已经连上了。要换成这台，在手机上点“换一个配对码”。");

    /// <summary>In the field onto which a folder is dropped.</summary>
    public static string DropHere => UiLanguage.Pick("Drop the game's folder here", "把游戏文件夹拖到这里");

    /// <summary>The button that chooses a folder.</summary>
    public static string ChooseFolder => UiLanguage.Pick("Choose a folder", "选择文件夹");

    /// <summary>The button that chooses a zip.</summary>
    public static string ChooseZip => UiLanguage.Pick("Choose a zip", "选择 zip 压缩包");

    /// <summary>The button that lets the chosen folder or zip go.</summary>
    public static string ChooseOther => UiLanguage.Pick("Choose something else", "选别的");

    /// <summary>Prepares the player for the browser's own question about a folder.</summary>
    public static string BrowserAsks => UiLanguage.Pick(
        "Your browser may ask whether to upload. Say yes: the files go to your phone only.",
        "浏览器可能会问是否上传，选“上传”就行，文件只会发到你的手机。");

    /// <summary>Why a folder is better than a zip.</summary>
    public static string ZipNeedsRoom => UiLanguage.Pick(
        "A folder is better: a zip needs its room twice.", "选文件夹更省空间：压缩包要占两份。");

    /// <summary>Why a folder with empty folders in it is better dropped.</summary>
    public static string EmptyFolders => UiLanguage.Pick(
        "A chosen folder comes without its empty folders. If the game needs them, drag the folder here or send a zip.",
        "用按钮选文件夹，里面的空文件夹传不过去。游戏需要的话，把文件夹拖进来，或者传 zip。");

    /// <summary>More than one thing was dropped, or a single file that is no archive.</summary>
    public static string OnlyOne => UiLanguage.Pick(
        "One folder or one zip at a time.", "一次只能传一个文件夹，或者一个 zip。");

    /// <summary>An archive that the phone cannot unpack.</summary>
    public static string OtherArchive => UiLanguage.Pick(
        "The phone can't open this kind of archive. Unpack it on the computer, then choose the folder.",
        "这种压缩包手机打不开。先在电脑上解压，再选文件夹。");

    /// <summary>While a dropped folder is listed.</summary>
    public static string ReadingFolder => UiLanguage.Pick(
        "Reading the folder. Files so far: {count}.", "正在读取文件夹，已有 {count} 个文件。");

    /// <summary>The browser could not list a dropped folder.</summary>
    public static string Unreadable => UiLanguage.Pick(
        "The browser could not read that. Try the buttons to choose it instead.",
        "浏览器读不了拖进来的内容。点下面的按钮来选。");

    /// <summary>A transfer that the phone has in part.</summary>
    public static string Unfinished => UiLanguage.Pick(
        "{name} is not complete: {have} of {total}. Choose the same folder again to go on.",
        "上次没传完：{name}，{have} / {total}。再选一次同一个文件夹，就会接着传。");

    /// <summary>A zip that the phone has in part.</summary>
    public static string UnfinishedZip => UiLanguage.Pick(
        "{name} is not complete: {have} of {total}. Choose the same zip again to go on.",
        "上次没传完：{name}，{have} / {total}。再选一次同一个压缩包，就会接着传。");

    /// <summary>While the data goes to the phone.</summary>
    public static string Sending => UiLanguage.Pick(
        "Sending, {have} of {total}. Keep this page open and the computer awake.",
        "正在发送，{have} / {total}。别关这个网页，也别让电脑睡眠。");

    /// <summary>The phone waits for the player's answer about a folder or a zip.</summary>
    public static string AnswerOnPhone => UiLanguage.Pick(
        "This is not the same as before. Answer on the phone.",
        "这次选的和上次的不一样。在手机上选要不要重新传。");

    /// <summary>The player said no to sending files again.</summary>
    public static string Kept => UiLanguage.Pick("The phone kept what has arrived.", "手机保留了已经收到的部分。");

    /// <summary>No answer from the phone.</summary>
    public static string CutOff => UiLanguage.Pick(
        "The phone can't be reached. Trying again. Check that its page is still open.",
        "连不上手机，正在重试。看看手机上的接收页面还开着没有。");

    /// <summary>The browser could not read a file that it had listed, or the zip.</summary>
    public static string FileChanged => UiLanguage.Pick(
        "This file can't be read or has changed: {name}. Close what uses it, then choose the folder or the zip again.",
        "这个文件读不了，或者刚刚改过：{name}。先关掉正在用它的程序，再选一次文件夹或压缩包。");

    /// <summary>A name that Windows refuses.</summary>
    public static string BadName => UiLanguage.Pick(
        "Windows does not allow this file name: {name}", "这个文件名在 Windows 上不能用：{name}");

    /// <summary>Two names that are one on Windows or on the phone.</summary>
    public static string SameNames => UiLanguage.Pick(
        "Two names are the same for Windows: {name}", "有两个名字在 Windows 上算同一个：{name}");

    /// <summary>A path that the phone cannot hold.</summary>
    public static string PathTooLong => UiLanguage.Pick("This path is too long: {name}", "这个路径太长了：{name}");

    /// <summary>A folder without a program.</summary>
    public static string NoProgram => UiLanguage.Pick(
        "There is no Windows program in this folder. Choose the folder that holds the game's .exe.",
        "这个文件夹里没有 Windows 程序。选游戏 .exe 所在的文件夹。");

    /// <summary>More files than one transfer takes.</summary>
    public static string TooManyFiles => UiLanguage.Pick(
        "There are too many files for one transfer.", "文件太多，一次传不了。");

    /// <summary>The phone could not read the list of files.</summary>
    public static string BadList => UiLanguage.Pick(
        "The phone could not read the list of files. Choose the folder again.",
        "手机读不懂这个文件列表。再选一次文件夹。");

    /// <summary>Another folder is unfinished on the phone.</summary>
    public static string OtherFolder => UiLanguage.Pick(
        "{name} is not complete on the phone. Finish it first, or delete it there.",
        "手机上还有没传完的：{name}。先把它传完，或者在手机上删掉。");

    /// <summary>The phone has too little free space.</summary>
    public static string NoRoom => UiLanguage.Pick(
        "The phone has too little space. Free {size} there to go on.",
        "手机空间不够。腾出 {size} 后会接着传。");

    /// <summary>A Windows program runs on the phone.</summary>
    public static string ProgramRuns => UiLanguage.Pick(
        "A program runs on the phone, so nothing can be received now.", "手机上有程序在运行，现在不能接收。");

    /// <summary>The phone could not write the files.</summary>
    public static string Failed => UiLanguage.Pick(
        "The phone could not store the files. Trying again.", "手机没能存下文件，正在重试。");

    /// <summary>Everything has arrived.</summary>
    public static string Done => UiLanguage.Pick("Done. Go on with your phone.", "发完了。接下来看手机。");
}
