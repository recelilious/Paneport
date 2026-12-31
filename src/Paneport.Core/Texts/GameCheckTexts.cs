// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Texts;

/// <summary>The words about the check program that the app brings.</summary>
public static class GameCheckTexts
{
    /// <summary>The name of the title, which takes the place of the one in its entry.</summary>
    public static string Name => UiLanguage.Pick("Game check", "游戏自检");

    /// <summary>Where the title comes from, on the shelf and on its page.</summary>
    public static string ComesWithPaneport => UiLanguage.Pick("Comes with Paneport", "Paneport 自带");

    /// <summary>What it is for, under the button that starts it.</summary>
    public static string Explained => UiLanguage.Pick(
        "Shows what arrives inside Windows: gamepad, keys, mouse and touch, the picture and the sound. "
        + "To play a game afterwards, close Paneport and open it again.",
        "看看手柄、按键、鼠标、触摸、画面和声音有没有传进 Windows。检查完要先关闭 Paneport 再打开，才能玩游戏。");

    /// <summary>The notice over the program as it starts.</summary>
    public static string AtTheStart => UiLanguage.Pick(
        "What arrives in Windows lights up. End it from the menu.",
        "传进 Windows 的会亮起来。要结束，点菜单里的“结束”。");

    /// <summary>The note under its row on the page that checks the input.</summary>
    public static string FromTheInputCheck => UiLanguage.Pick(
        "See whether the same arrives inside Windows.",
        "看看同样的操作有没有传进 Windows。");
}
