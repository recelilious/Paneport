// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Texts;

/// <summary>The texts of the developer mode.</summary>
public static class DeveloperTexts
{
    /// <summary>The page's heading, and the name of its row and its switch.</summary>
    public static string Header => UiLanguage.Pick("Developer mode", "开发者模式");

    /// <summary>The value of the row in Settings.</summary>
    public static string IsOn => UiLanguage.Pick("On", "已打开");

    /// <summary>A tap on the version while the mode is on.</summary>
    public static string IsOnAlready => UiLanguage.Pick("Developer mode is already on", "开发者模式已经打开");

    /// <summary>The taps that are still missing.</summary>
    public static string TapsLeft(int taps) => UiLanguage.Pick(
        string.Create(
            CultureInfo.InvariantCulture,
            $"{taps} more {(taps == 1 ? "tap turns" : "taps turn")} on developer mode"),
        string.Create(CultureInfo.InvariantCulture, $"再点 {taps} 次，打开开发者模式"));

    /// <summary>The question before the mode is turned on.</summary>
    public static string OnQuestion => UiLanguage.Pick("Turn on developer mode?", "打开开发者模式？");

    /// <summary>What turning it on brings.</summary>
    public static string OnExplained => UiLanguage.Pick(
        "Settings gets one more row, with tools for testing and for finding faults. You do not need them to play.",
        "设置里会多一项，放着诊断和排查问题用的工具。平时玩游戏用不到。");

    /// <summary>The button that turns it on.</summary>
    public static string TurnOn => UiLanguage.Pick("Turn on", "打开");

    /// <summary>What turning it off brings.</summary>
    public static string OffExplained => UiLanguage.Pick(
        "When you turn it off, this page leaves Settings, and the app is as before. To turn it on again, tap the version several times.",
        "关掉以后，这一页会从设置里消失，应用回到平时的样子。想再打开，连续点几次版本号。");

    /// <summary>The question before the mode is turned off.</summary>
    public static string OffQuestion => UiLanguage.Pick("Turn off developer mode?", "关闭开发者模式？");

    /// <summary>What happens to the records.</summary>
    public static string OffQuestionExplained => UiLanguage.Pick(
        "Its pages are put away. No record is deleted.",
        "这些页面会收起来，记录不会删除。");

    /// <summary>The button that turns it off.</summary>
    public static string TurnOff => UiLanguage.Pick("Turn off", "关闭");

    /// <summary>The row of the diagnostics.</summary>
    public static string Diagnostics => UiLanguage.Pick("Diagnostics", "诊断");

    /// <summary>What the diagnostics hold.</summary>
    public static string DiagnosticsHolds => UiLanguage.Pick(
        "Memory, entitlements, storage and the crash record",
        "内存、权限、存储和崩溃记录");

    /// <summary>The row of the JIT setup page.</summary>
    public static string Preparation => UiLanguage.Pick("Details of the preparation", "准备的细节");

    /// <summary>What that page holds.</summary>
    public static string PreparationHolds => UiLanguage.Pick("JIT and the helper apps", "JIT 和助手应用");

    /// <summary>The preparation is done.</summary>
    public static string Ready => UiLanguage.Pick("Ready", "已就绪");

    /// <summary>The preparation is missing, runs or failed.</summary>
    public static string NotReady => UiLanguage.Pick("Not ready", "还没就绪");

    /// <summary>The heading over what the mode adds to a title's page.</summary>
    public static string OnATitle => UiLanguage.Pick("Developer", "开发者");

    /// <summary>The file that an added program starts with.</summary>
    public static string Program => UiLanguage.Pick("File that starts", "启动的文件");

    /// <summary>Why a title starts this way, or why it does not start.</summary>
    public static string Reasons => UiLanguage.Pick("Reasons", "原因");

    /// <summary>What the title's report in the compatibility database says.</summary>
    public static string ReportNotes => UiLanguage.Pick("Notes of the report", "报告里的备注");

    /// <summary>The heading over what only a test build has.</summary>
    public static string TestBuildOnly => UiLanguage.Pick("Only in the test build", "测试版才有");

    /// <summary>The row of the test programs.</summary>
    public static string TestPrograms => UiLanguage.Pick("Test programs", "测试程序");

    /// <summary>Which builds have them.</summary>
    public static string TestBuildExplained => UiLanguage.Pick(
        "Only the test build contains these programs. A release does not.",
        "只有测试版带这些程序，平时发布的版本不带。");
}
