// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Texts;

/// <summary>The texts of the sheet that prepares the phone before a game.</summary>
public static class PreparationTexts
{
    /// <summary>The heading of the sheet, also while it asks and waits.</summary>
    public static string Header => UiLanguage.Pick("Get ready to play", "准备开玩");

    /// <summary>What will happen, before the helper app is opened.</summary>
    public static string AsksText => UiLanguage.Pick(
        "The screen switches to the helper app and comes back after a few seconds. Then the game starts. This is needed once each time you open Paneport. From the next time on it happens by itself.",
        "画面会切到助手应用，几秒后回来，然后直接进游戏。每次打开 Paneport 后要做一次，以后会自动切过去。");

    /// <summary>The button that opens the helper app.</summary>
    public static string Continue => UiLanguage.Pick("Continue", "继续");

    /// <summary>The button that leaves the sheet.</summary>
    public static string Later => UiLanguage.Pick("Not now", "以后再说");

    /// <summary>What to do while the helper app has not answered.</summary>
    public static string WaitsText => UiLanguage.Pick(
        "Waiting for StikDebug. If the screen does not come back by itself, switch back to Paneport.",
        "正在等 StikDebug。要是没有自动切回来，自己回到 Paneport 就行。");

    /// <summary>The heading while the preparation runs.</summary>
    public static string WorksHeading => UiLanguage.Pick("Getting ready", "正在准备");

    /// <summary>What follows the preparation.</summary>
    public static string WorksText => UiLanguage.Pick("Almost done. Then the game starts.", "马上就好，然后直接进游戏。");

    /// <summary>The heading when iOS did not open StikDebug.</summary>
    public static string NotOpenedHeading => UiLanguage.Pick("StikDebug did not open", "没能打开 StikDebug");

    /// <summary>What to check when iOS did not open StikDebug.</summary>
    public static string NotOpenedText => UiLanguage.Pick(
        "Check that StikDebug is installed, then try again.", "看看 StikDebug 装好没有，再试一次。");

    /// <summary>The heading when StikDebug has not attached.</summary>
    public static string NotConnectedHeading => UiLanguage.Pick("Not connected yet", "还没有连上");

    /// <summary>What to check when StikDebug has not attached.</summary>
    public static string NotConnectedText => UiLanguage.Pick(
        "Check that Clash Mi or LocalDevVPN is on, then try again.", "看看 Clash Mi 或 LocalDevVPN 开了没有，再试一次。");

    /// <summary>The button that opens the helper app again.</summary>
    public static string TryAgain => UiLanguage.Pick("Try again", "再试一次");

    /// <summary>The button that opens the help.</summary>
    public static string MoreHelp => UiLanguage.Pick("More help", "看更多办法");

    /// <summary>The heading when the preparation failed.</summary>
    public static string FailedHeading => UiLanguage.Pick("It did not work this time", "这次没准备好");

    /// <summary>What to do when the preparation failed.</summary>
    public static string FailedText => UiLanguage.Pick(
        "Close Paneport, open it again and start the game again.", "关闭 Paneport，再打开它，重新开始游戏就行。");
}
