// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Texts;

/// <summary>The texts of the page that unpacks a zip, in the sheet that adds a program.</summary>
public static class UnzipTexts
{
    /// <summary>The page's heading.</summary>
    public static string Header => UiLanguage.Pick("Unzip", "解压");

    /// <summary>While the zip is looked through.</summary>
    public static string Reading => UiLanguage.Pick("Reading the zip.", "正在读取压缩包。");

    /// <summary>The button that unpacks and goes on to the program.</summary>
    public static string UnzipAndGoOn => UiLanguage.Pick("Unzip and go on", "解压并继续");

    /// <summary>The line below that button.</summary>
    public static string ZipGoes => UiLanguage.Pick(
        "Once everything is unpacked, the zip is deleted.", "全部解压好以后，会删掉这个压缩包。");

    /// <summary>While it is unpacked.</summary>
    public static string Unpacking => UiLanguage.Pick(
        "Keep Paneport open until it is done.", "解压完之前别关掉 Paneport。");

    /// <summary>How much room the contents take.</summary>
    public static string Takes(string size) => UiLanguage.Pick(
        $"Unpacked, it takes {size}.", $"解压后占 {size}。");

    /// <summary>The contents do not fit.</summary>
    public static string NoRoom(string size) => UiLanguage.Pick(
        $"There is not enough space. Free {size} to unzip it.", $"手机空间不够。再腾出 {size} 才能解压。");

    /// <summary>How much is unpacked.</summary>
    public static string Progress(string done, string total) =>
        UiLanguage.Pick($"{done} of {total}", $"已解压 {done}，共 {total}");
}
