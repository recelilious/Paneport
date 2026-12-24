// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Texts;

/// <summary>What the Steam service answers when a step or the session does not work.</summary>
public static class SteamTexts
{
    /// <summary>The connection ended during a step.</summary>
    public static string ConnectionEnded => UiLanguage.Pick(
        "The connection to Steam ended. Try the step again once the session has logged on again.",
        "和 Steam 的连接断了。等重新登录上以后再试一次。");

    /// <summary>Steam failed a request.</summary>
    public static string SteamFailed => UiLanguage.Pick(
        "Steam could not complete the request. Try the step again.",
        "Steam 没能完成这个请求。再试一次。");

    /// <summary>Steam did not answer.</summary>
    public static string NoAnswer => UiLanguage.Pick(
        "Steam did not answer in time. Try the step again.",
        "Steam 迟迟没有回应。再试一次。");

    /// <summary>The library could not be read from Steam.</summary>
    public static string LibraryUnreadable => UiLanguage.Pick(
        "Steam's library could not be read. Try again.",
        "没能读取 Steam 里的游戏列表。再试一次。");

    /// <summary>A step that needs a sign-in.</summary>
    public static string SignInFirst => UiLanguage.Pick("Sign in first.", "先登录。");

    /// <summary>Steam's information about a title did not arrive.</summary>
    public static string NotFetched => UiLanguage.Pick(
        "Steam's information about this title could not be fetched. Try again later.",
        "没取到它的 Steam 信息。过一会儿再试。");

    /// <summary>The account logged on elsewhere.</summary>
    public static string LoggedInElsewhere => UiLanguage.Pick(
        "Steam logged this session off because the account logged on elsewhere.",
        "这个账号在别处登录了，所以 Steam 让这边退出了。");

    /// <summary>Another session replaced this one.</summary>
    public static string SessionReplaced => UiLanguage.Pick(
        "Steam logged this session off because another session of the account replaced it.",
        "这个账号的另一处登录顶替了这边，所以 Steam 让这边退出了。");

    /// <summary>Steam logged off again and again.</summary>
    public static string KeptLoggingOff(string result) => UiLanguage.Pick(
        $"Steam kept logging the session off ({result}), so Paneport stopped logging on again.",
        $"Steam 一再让 Paneport 退出登录（{result}），Paneport 不再重新登录了。");

    /// <summary>Every attempt to connect failed.</summary>
    public static string Unreachable(int attempts) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Paneport could not reach Steam after {attempts} attempts."),
        string.Create(CultureInfo.InvariantCulture, $"试了 {attempts} 次，Paneport 还是连不上 Steam。"));
}
