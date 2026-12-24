// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Texts;

/// <summary>The texts of the list of open-source licenses.</summary>
public static class LicenseTexts
{
    /// <summary>The page's heading.</summary>
    public static string Header => UiLanguage.Pick("Open-source licenses", "开源许可");

    /// <summary>What the list holds.</summary>
    public static string Introduction => UiLanguage.Pick(
        "Paneport contains these components. Each keeps its own license; tap one to read its full text.",
        "Paneport 包含下面这些组件。每个组件各用自己的许可，点一个可以看全文。");

    /// <summary>A build without notices.</summary>
    public static string Placeholder => UiLanguage.Pick(
        "This build carries no license notices. The iPhone app lists every component here.",
        "这个版本不带许可声明。iPhone 应用里会在这儿列出所有组件。");

    /// <summary>The notices are missing.</summary>
    public static string Missing => UiLanguage.Pick(
        "The license notices are missing from this build.",
        "这个版本缺少许可声明。");

    /// <summary>The notices cannot be read.</summary>
    public static string Malformed => UiLanguage.Pick(
        "The license notices of this build cannot be read.",
        "这个版本的许可声明读不出来。");

    /// <summary>One license text is missing.</summary>
    public static string TextMissing => UiLanguage.Pick(
        "This text is missing from this build.",
        "这个版本缺少这份全文。");
}
