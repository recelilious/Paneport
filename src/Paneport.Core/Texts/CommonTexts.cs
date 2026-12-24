// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Texts;

/// <summary>The words that more than one page uses.</summary>
public static class CommonTexts
{
    /// <summary>The button that goes back a page.</summary>
    public static string Back => UiLanguage.Pick("Back", "返回");

    /// <summary>The button that stops an action before it happens.</summary>
    public static string Cancel => UiLanguage.Pick("Cancel", "取消");

    /// <summary>The button that pauses a download.</summary>
    public static string Pause => UiLanguage.Pick("Pause", "暂停");

    /// <summary>The button that goes on with a paused download.</summary>
    public static string Resume => UiLanguage.Pick("Resume", "继续");

    /// <summary>The button that runs a failed action once more.</summary>
    public static string TryAgain => UiLanguage.Pick("Try again", "再试一次");

    /// <summary>The button that asks to cancel a download.</summary>
    public static string CancelDownload => UiLanguage.Pick("Cancel download", "取消下载");

    /// <summary>The answer that keeps what a question asks to delete.</summary>
    public static string KeepIt => UiLanguage.Pick("Keep it", "保留");

    /// <summary>The answer that deletes what a question asks to delete.</summary>
    public static string RemoveIt => UiLanguage.Pick("Remove it", "删除");

    /// <summary>A page whose data could not be loaded.</summary>
    public static string PageNotLoaded => UiLanguage.Pick(
        "This page could not load its data.",
        "这一页的内容没能读出来。");

    /// <summary>A switch that is on.</summary>
    public static string On => UiLanguage.Pick("On", "开");

    /// <summary>A switch that is off.</summary>
    public static string Off => UiLanguage.Pick("Off", "关");
}
