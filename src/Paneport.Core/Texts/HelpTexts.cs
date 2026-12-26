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
        + "StikDebug does that, and LocalDevVPN lets it reach this iPhone. It is needed once each time you open Paneport.",
        "玩 Windows 游戏时，Paneport 要一边运行，一边把游戏翻译成 iPhone 能用的代码。"
        + "iOS 要求先有另一个应用来连接一下，才让这些代码运行。"
        + "StikDebug 负责连接，LocalDevVPN 帮它连到这台 iPhone。每次打开 Paneport 做一次就行。");

    /// <summary>The question on a preparation that fails.</summary>
    public static string PreparationQuestion => UiLanguage.Pick("The preparation keeps failing", "准备总是不成功");

    /// <summary>The answer on a preparation that fails.</summary>
    public static string PreparationAnswer => UiLanguage.Pick(
        "Close LocalDevVPN, StikDebug and Paneport, and wait a few seconds. Then open LocalDevVPN first and "
        + "Paneport after it, and prepare again. To open only Paneport again is usually not enough.",
        "把 LocalDevVPN、StikDebug 和 Paneport 都关掉，等几秒。然后先打开 LocalDevVPN，再打开 Paneport，重新准备。"
        + "只重开 Paneport 通常不够。");

    /// <summary>The question on a game that closed.</summary>
    public static string ClosedQuestion => UiLanguage.Pick("A game closed by itself", "游戏突然关了");

    /// <summary>The answer on a game that closed.</summary>
    public static string ClosedAnswer => UiLanguage.Pick(
        "Most likely the memory ran out. Close other apps and try again, or lower the resolution on the game's page.",
        "多半是内存不够。关掉别的应用再试，或者在程序页把分辨率调低。");

    /// <summary>The question on saved games.</summary>
    public static string SavesQuestion => UiLanguage.Pick("Can saved games get lost?", "存档会丢吗？");

    /// <summary>The answer on saved games.</summary>
    public static string SavesAnswer => UiLanguage.Pick(
        "When you remove a game, the saves in its folder go with it. Nothing backs them up by itself. "
        + "You can export them in Settings.",
        "删除游戏时，放在游戏文件夹里的存档会一起删掉。存档没有自动备份，可以在设置里导出。");
}
