// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Texts;

/// <summary>The texts of the page after a game.</summary>
public static class GameEndTexts
{
    /// <summary>The heading of an end without a name.</summary>
    public static string GameHasEnded => UiLanguage.Pick("The game has ended", "游戏已结束");

    /// <summary>The heading of a game that closed by itself, without a name.</summary>
    public static string GameClosedByItself => UiLanguage.Pick("The game closed by itself", "游戏突然关了");

    /// <summary>The heading of a game that did not start, without a name.</summary>
    public static string GameCouldNotStart => UiLanguage.Pick("The game could not start", "游戏没能启动");

    /// <summary>What to do after a game that ended.</summary>
    public static string ToPlayAgain => UiLanguage.Pick(
        "To play again, or to play another game, close Paneport and open it again.",
        "想再玩一局，或者换个游戏，要先关闭 Paneport 再打开。");

    /// <summary>What to do after a game that did not end well.</summary>
    public static string ToTryAgain => UiLanguage.Pick(
        "To try again, close Paneport and open it again.",
        "想再试一次，要先关闭 Paneport 再打开。");

    /// <summary>
    /// A game that was started without Steam ended soon, and no other cause is known
    /// (start-without-steam.md section 7). It is a guess and says so.
    /// </summary>
    public static string MayNeedSteam => UiLanguage.Pick(
        "It was started without Steam, and may need it.",
        "这次没有通过 Steam 启动。这个游戏可能离不开 Steam。");

    /// <summary>The program ended soon and well, and nothing of it was seen.</summary>
    public static string NoPicture => UiLanguage.Pick(
        "Paneport saw no picture from it this time.",
        "这次 Paneport 没有看到它的画面。");

    /// <summary>The heading of an end.</summary>
    public static string HasEnded(string name) => UiLanguage.Pick($"{name} has ended", $"{name}已结束");

    /// <summary>The heading of a game that closed by itself.</summary>
    public static string ClosedByItself(string name) => UiLanguage.Pick($"{name} closed by itself", $"{name}突然关了");

    /// <summary>The heading of a game that did not start.</summary>
    public static string CouldNotStart(string name) => UiLanguage.Pick($"{name} could not start", $"{name}没能启动");

    /// <summary>How long the game was played, in whole minutes.</summary>
    public static string Played(TimeSpan time)
    {
        var total = (long)time.TotalMinutes;
        if (total < 1)
        {
            return UiLanguage.Pick("You played for less than a minute.", "这次玩了不到 1 分钟。");
        }

        var (hours, minutes) = (total / 60, total % 60);
        List<string> english = [];
        List<string> chinese = [];
        if (hours > 0)
        {
            english.Add(string.Create(CultureInfo.InvariantCulture, $"{hours} {(hours == 1 ? "hour" : "hours")}"));
            chinese.Add(string.Create(CultureInfo.InvariantCulture, $"{hours} 小时"));
        }

        if (minutes > 0)
        {
            english.Add(string.Create(CultureInfo.InvariantCulture, $"{minutes} {(minutes == 1 ? "minute" : "minutes")}"));
            chinese.Add(string.Create(CultureInfo.InvariantCulture, $"{minutes} 分钟"));
        }

        return UiLanguage.Pick($"You played for {string.Join(' ', english)}.", $"这次玩了 {string.Join(' ', chinese)}。");
    }
}
