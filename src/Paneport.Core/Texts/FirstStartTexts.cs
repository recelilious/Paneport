// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Texts;

/// <summary>The texts of the first start (<c>docs/design/native-pages.md</c>).</summary>
public static class FirstStartTexts
{
    /// <summary>The heading.</summary>
    public static string Header => UiLanguage.Pick("Welcome to Paneport", "欢迎使用 Paneport");

    /// <summary>The sentences under the heading.</summary>
    public static string Introduction => UiLanguage.Pick(
        "Play the games of your PC on your iPhone. Three steps, and only once.",
        "在 iPhone 上玩你电脑里的游戏。三步就好，以后不用再做。");

    /// <summary>The first step.</summary>
    public static string GamesName => UiLanguage.Pick("Bring your games in", "接入你的游戏");

    /// <summary>What the first step asks for.</summary>
    public static string GamesDetail => UiLanguage.Pick("Sign in to Steam, or add a program from a file.", "登录 Steam，或从文件添加。");

    /// <summary>The second step.</summary>
    public static string HelpersName => UiLanguage.Pick("Set up the helper apps", "装好助手应用");

    /// <summary>What the second step asks for.</summary>
    public static string HelpersDetail => UiLanguage.Pick(
        "Install StikDebug and the VPN from its guide, and finish their own setup.",
        "安装 StikDebug 和它教程里的 VPN，并设好。");

    /// <summary>The third step.</summary>
    public static string GameName => UiLanguage.Pick("Choose a game", "选一个游戏");

    /// <summary>What the third step says.</summary>
    public static string GameDetail => UiLanguage.Pick("Once it is downloaded, you can play.", "下载好就能玩。");

    /// <summary>What a screen reader says of a step with a check mark.</summary>
    public static string StepDone => UiLanguage.Pick("Done.", "已完成。");

    /// <summary>The button with which the player says that the second step is done.</summary>
    public static string HelpersReady => UiLanguage.Pick("The helper apps are set up", "助手应用已设好");

    /// <summary>The button that explains the helper apps.</summary>
    public static string WhyHelpers => UiLanguage.Pick("Why are they needed?", "为什么需要它？");

    /// <summary>The button that ends the first start after its last step.</summary>
    public static string ToShelf => UiLanguage.Pick("Go to the library", "去书架");

    /// <summary>The button that ends the first start at any step.</summary>
    public static string Later => UiLanguage.Pick("Not now", "以后再说");
}
