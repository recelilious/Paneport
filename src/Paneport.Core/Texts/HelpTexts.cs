// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Texts;

/// <summary>The questions and answers of the help page (<c>docs/design/native-pages.md</c>).</summary>
public static class HelpTexts
{
    /// <summary>The heading, and the row in Settings.</summary>
    public static string Header => UiLanguage.Pick("Help", "遇到问题");

    /// <summary>The question on the helper apps.</summary>
    public static string HelpersQuestion => UiLanguage.Pick("Why are the helper apps needed?", "为什么需要助手应用？");

    /// <summary>The answer on the helper apps.</summary>
    public static string HelpersAnswer => UiLanguage.Pick(
        "To play a Windows game, Paneport translates it into code for the iPhone while you play. "
        + "iOS runs such code only after another app has connected to Paneport for a moment. "
        + "StikDebug does that, and a VPN, Clash Mi or LocalDevVPN, lets it reach this iPhone. "
        + "It is needed once each time you open Paneport.",
        "玩 Windows 游戏时，Paneport 要一边运行，一边把游戏翻译成 iPhone 能用的代码。"
        + "iOS 要求先有另一个应用来连接一下，才让这些代码运行。"
        + "StikDebug 负责连接，VPN（Clash Mi 或 LocalDevVPN）帮它连到这台 iPhone。每次打开 Paneport 做一次就行。");

    /// <summary>The question on a preparation that fails.</summary>
    public static string PreparationQuestion => UiLanguage.Pick("The preparation keeps failing", "准备总是不成功");

    /// <summary>The answer on a preparation that fails.</summary>
    public static string PreparationAnswer => UiLanguage.Pick(
        "Close Paneport in the app switcher, open it again and prepare again. "
        + "If StikDebug cannot connect, check that Clash Mi or LocalDevVPN is on.",
        "在应用切换器里关掉 Paneport，再打开，重新准备。"
        + "如果 StikDebug 连不上，看看 Clash Mi 或 LocalDevVPN 开了没有。");

    /// <summary>The question on a game that closed.</summary>
    public static string ClosedQuestion => UiLanguage.Pick("A game closed by itself", "游戏突然关了");

    /// <summary>The answer on a game that closed.</summary>
    public static string ClosedAnswer => UiLanguage.Pick(
        "Most likely the memory ran out. Close other apps and try again, or lower the resolution on the game's page.",
        "多半是内存不够。关掉别的应用再试，或者在程序页把分辨率调低。");

    /// <summary>The question on saved games.</summary>
    public static string SavesQuestion => UiLanguage.Pick("Can saved games get lost?", "存档会丢吗？");

    /// <summary>
    /// The answer on saved games. The export holds the user's folder of the Windows files, what the games wrote into
    /// their own folders, the registry entries of programs and the shared folders of Windows, and nothing of other
    /// places.
    /// </summary>
    public static string SavesAnswer => UiLanguage.Pick(
        "When you remove a game, the saves in its folder go with it. You can export them first: the question before "
        + "the removal has a button for it. Nothing backs up saves by itself. "
        + $"\"{SaveTexts.Export}\" in Settings copies what your games saved in their own folders and in the usual places of Windows to the Files app. "
        + "Saves in other places are not copied. "
        + $"What is in a game's folder can also be shared from the {FileTexts.Header} page, apart from files that Steam installed.",
        "删除游戏时，放在游戏文件夹里的存档会一起删掉。"
        + $"删除前的提问里有“{SaveTexts.ExportFirst}”，可以先导出来。存档没有自动备份。"
        + $"设置里的“{SaveTexts.Export}”会把游戏存在自己文件夹和 Windows 常用位置里的内容都拷到“文件”应用。其他地方的存档不会拷贝。"
        + $"游戏文件夹里的文件也可以在“{FileTexts.Header}”页里自己{FileTexts.Share}，Steam 装的除外。");

    /// <summary>The button that shares the record of the last session.</summary>
    public static string SendReport => UiLanguage.Pick("Send a problem report", "发一份问题报告");

    /// <summary>What is taken out of the report. It promises no more, because no redaction is certain.</summary>
    public static string ReportLeavesOut => UiLanguage.Pick(
        "Account names and passwords are taken out of it first.", "会先去掉里面的账号和密码。");
}
