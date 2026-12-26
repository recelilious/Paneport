// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Texts;

/// <summary>The texts of the shelf's line about the last run.</summary>
public static class LastRunTexts
{
    /// <summary>Said after a run that crashed.</summary>
    public static string Crashed => UiLanguage.Pick("Paneport crashed the last time.", "上次运行时 Paneport 崩溃了。");

    /// <summary>Said after a game session that has no end.</summary>
    public static string CutOff => UiLanguage.Pick("The last game did not end properly.", "上次的游戏没有正常结束。");

    /// <summary>Added when the last memory reading was near the limit.</summary>
    public static string MemoryRanOut => UiLanguage.Pick("Most likely the memory ran out.", "多半是内存不够。");

    /// <summary>What a screen reader says of the line's cross.</summary>
    public static string Dismiss => UiLanguage.Pick("Close this note", "关掉这条提示");
}
