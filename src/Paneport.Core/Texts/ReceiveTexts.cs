// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Texts;

/// <summary>
/// The texts of the app's page that receives a game from a computer. The texts of the page in the
/// computer's browser are those of <see cref="ReceivePageTexts"/>.
/// </summary>
public static class ReceiveTexts
{
    /// <summary>The page's heading, and the row that leads to it.</summary>
    public static string Header => UiLanguage.Pick("Receive from a computer", "从电脑接收");

    /// <summary>Over the address.</summary>
    public static string Address => UiLanguage.Pick("Address", "地址");

    /// <summary>Over the six digits.</summary>
    public static string Code => UiLanguage.Pick("Code", "配对码");

    /// <summary>Before the phone listens.</summary>
    public static string Opening => UiLanguage.Pick("Getting ready to receive.", "正在准备接收。");

    /// <summary>Over the address and the code.</summary>
    public static string Waiting => UiLanguage.Pick(
        "Open this address in a browser on your computer, then type the code.",
        "在电脑的浏览器里打开这个地址，再输入配对码。");

    /// <summary>The smaller line under the address and the code.</summary>
    public static string SameNetwork => UiLanguage.Pick(
        "The computer and the phone need the same Wi-Fi. Don't use a public one: others may see the files you send.",
        "电脑和手机要连同一个 Wi-Fi。别在公共 Wi-Fi 上用，别人可能看到你传的文件。");

    /// <summary>What to look at when the address does not open.</summary>
    public static string Help => UiLanguage.Pick(
        "It doesn't open? Check that both use the same Wi-Fi. Guest Wi-Fi often keeps devices apart, and a VPN or "
        + "proxy on either side can block it. On a Mac, allow the browser to use the local network.",
        "打不开？看看是不是同一个 Wi-Fi。访客 Wi-Fi 常常不让设备互相连接，手机或电脑上的 VPN、代理也可能挡住。用 Mac 的话，"
        + "要允许浏览器访问本地网络。");

    /// <summary>The phone changed networks, so the address and the code are others.</summary>
    public static string AddressChanged => UiLanguage.Pick(
        "The network changed, and so did the address. Open the new one on the computer and type the new code. "
        + "What has arrived is kept.",
        "网络变了，地址也换了。在电脑上打开新地址，再输入新的配对码。已经收到的都还在。");

    /// <summary>A computer typed the code.</summary>
    public static string Connected => UiLanguage.Pick("The computer is connected", "电脑连上了");

    /// <summary>What to do then.</summary>
    public static string ChooseThere => UiLanguage.Pick(
        "Choose the game's folder there.", "在电脑上选游戏的文件夹。");

    /// <summary>The button that ends the session and makes another code.</summary>
    public static string NewCode => UiLanguage.Pick("New code", "换一个配对码");

    /// <summary>
    /// The button that goes on with the folder that the computer chose, which deletes what does not
    /// fit it.
    /// </summary>
    public static string SendAgain => UiLanguage.Pick("Go on", "继续传");

    /// <summary>The button that keeps what has arrived.</summary>
    public static string NotNow => UiLanguage.Pick("Not now", "先不传");

    /// <summary>While the files arrive.</summary>
    public static string Receiving => UiLanguage.Pick(
        "Stay on this page and don't lock the phone until it is done.", "传完之前别离开这一页，也别锁屏。");

    /// <summary>All the files are there, and the phone moves them into place.</summary>
    public static string Finishing => UiLanguage.Pick(
        "Everything is here. Putting the files in place.", "都收到了，正在整理文件。");

    /// <summary>The computer has not been heard for a while.</summary>
    public static string CutOff => UiLanguage.Pick("The connection was lost", "连接断了");

    /// <summary>What becomes of it.</summary>
    public static string ComesBack => UiLanguage.Pick(
        "It comes back by itself. What has arrived is kept.", "会自己重连，已经收到的都还在。");

    /// <summary>The button that deletes an unfinished transfer.</summary>
    public static string DeleteArrived => UiLanguage.Pick("Delete what has arrived", "删除已收到的部分");

    /// <summary>What the page asks before it closes while files arrive.</summary>
    public static string LeaveQuestion => UiLanguage.Pick("Stop receiving?", "停止接收？");

    /// <summary>What closing it brings.</summary>
    public static string ArrivedIsKept => UiLanguage.Pick(
        "What has arrived is kept. Next time the computer sends the rest.", "已经收到的会留着，下次接着传。");

    /// <summary>The button that closes it.</summary>
    public static string Stop => UiLanguage.Pick("Stop", "停止");

    /// <summary>The button that stays on the page.</summary>
    public static string KeepReceiving => UiLanguage.Pick("Keep receiving", "继续接收");

    /// <summary>Everything is there, and the next page comes in a moment.</summary>
    public static string Arrived => UiLanguage.Pick("Everything has arrived.", "都收到了。");

    /// <summary>There is no address for a computer to reach.</summary>
    public static string NoNetwork => UiLanguage.Pick("The phone is not connected to Wi-Fi", "手机没有连上 Wi-Fi");

    /// <summary>What to do then.</summary>
    public static string ConnectIt => UiLanguage.Pick(
        "Connect it to the same Wi-Fi as the computer.", "连上和电脑同一个 Wi-Fi，就能接收。");

    /// <summary>The code was wrong too many times.</summary>
    public static string TooManyCodes => UiLanguage.Pick(
        "The code was wrong too many times", "配对码输错太多次");

    /// <summary>What became of it.</summary>
    public static string HasStopped => UiLanguage.Pick(
        "Receiving has stopped. Receive again to get a new code.", "已经停止接收。重新接收会换一个配对码。");

    /// <summary>The button that starts to receive again.</summary>
    public static string ReceiveAgain => UiLanguage.Pick("Receive again", "重新接收");

    /// <summary>A Windows program runs.</summary>
    public static string ProgramRuns => UiLanguage.Pick("A program is running", "有程序在运行");

    /// <summary>What that means here.</summary>
    public static string OnceItHasEnded => UiLanguage.Pick(
        "Nothing can be received until it has ended.", "等它结束以后才能接收。");

    /// <summary>No port could be listened on.</summary>
    public static string NotOpened => UiLanguage.Pick("Receiving could not start", "没能开始接收");

    /// <summary>What to do then.</summary>
    public static string TryOrReopen => UiLanguage.Pick(
        "Try again, or open Paneport again.", "再试一次，或者重新打开 Paneport。");

    /// <summary>A folder or a zip that differs would take the place of what has arrived.</summary>
    public static string Differs(bool zip) => zip
        ? UiLanguage.Pick("This zip is not the same as before", "这个压缩包和上次的不一样")
        : UiLanguage.Pick("This folder is not the same as before", "这个文件夹和上次的不一样");

    /// <summary>
    /// What going on with it deletes. What of that is no longer chosen is never sent again.
    /// </summary>
    public static string WhatGoes(string name, string lost, string have) => UiLanguage.Pick(
        $"Of the {have} of {name} that arrived, {lost} no longer fit and will be deleted. What is missing is then sent.",
        $"“{name}”已经收到的 {have} 里，有 {lost} 对不上了，会删掉，再传缺的部分。");

    /// <summary>The room that is missing beside that question.</summary>
    public static string AlsoShort(string size) => UiLanguage.Pick(
        $"There is also not enough space: free {size}.", $"另外，手机空间不够，还要腾出 {size}。");

    /// <summary>How much has arrived.</summary>
    public static string Progress(string have, string total) =>
        UiLanguage.Pick($"{have} of {total}", $"已收到 {have}，共 {total}");

    /// <summary>How much has arrived, and how long the rest takes.</summary>
    public static string ProgressAndTime(string have, string total, string left) =>
        UiLanguage.Pick($"{have} of {total}, {left}", $"已收到 {have}，共 {total}，{left}");

    /// <summary>The line about an unfinished transfer on the page that receives.</summary>
    public static string Unfinished(bool zip, string name) => zip
        ? UiLanguage.Pick(
            $"{name} is not complete. Choose the same zip on the computer again to go on.",
            $"上次没传完：{name}。在电脑上再选一次同一个压缩包，就会接着传。")
        : UiLanguage.Pick(
            $"{name} is not complete. Choose the same folder on the computer again to go on.",
            $"上次没传完：{name}。在电脑上再选一次同一个文件夹，就会接着传。");

    /// <summary>What to ask before an unfinished transfer is deleted.</summary>
    public static string DeleteQuestion => UiLanguage.Pick("Delete what has arrived?", "删除已收到的部分？");

    /// <summary>What that deletion brings.</summary>
    public static string SentFromTheStart(string name, string size) => UiLanguage.Pick(
        $"{size} of {name} have arrived. It would have to be sent from the start.",
        $"“{name}”已经收到 {size}，删掉就要从头传。");

    /// <summary>The phone has too little free space.</summary>
    public static string NoRoom => UiLanguage.Pick("There is not enough space", "手机空间不够");

    /// <summary>How much has to go.</summary>
    public static string FreeToGoOn(string size) => UiLanguage.Pick(
        $"Free {size} on the phone. Then it goes on by itself.", $"腾出 {size} 后会自己接着传。");

    /// <summary>
    /// The smaller line of the row that leads to the page, while a transfer is unfinished.
    /// </summary>
    public static string RowUnfinished(string name, string have, string total) =>
        UiLanguage.Pick($"Not complete: {name}, {have} of {total}", $"没传完：{name}，{have} / {total}");
}
