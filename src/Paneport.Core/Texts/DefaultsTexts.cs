// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Texts;

/// <summary>
/// The texts of the page of the defaults and of a title's advanced settings
/// (<c>docs/design/native-pages.md</c> sections 11 and 23). A sentence that another page already says comes
/// from its table.
/// </summary>
public static class DefaultsTexts
{
    /// <summary>The page's heading, and the row of the settings that opens it.</summary>
    public static string Header => UiLanguage.Pick("Defaults", "默认设定");

    /// <summary>The line under the name of that row.</summary>
    public static string RowDetail => UiLanguage.Pick(
        "Picture, controls, language and compatibility",
        "画面、操作、语言和兼容");

    /// <summary>The note under that row.</summary>
    public static string RowExplained => UiLanguage.Pick(
        "All games and programs use these, from their next start. One that is changed on its own page keeps its own.",
        "所有游戏和程序都用这一套，下次开始时生效。单独改过的，按它自己的来。");

    /// <summary>The heading over the settings of the picture.</summary>
    public static string Picture => UiLanguage.Pick("Picture", "画面");

    /// <summary>The note below the picture's rows, which names the one that it is about.</summary>
    public static string HeatExplained => UiLanguage.Pick(
        "\"Frame rate when hot\" says how high the frame rate may go as the phone gets warm. A game with a limit of its own keeps that limit.",
        "“发热时的帧率”是手机变热时最多跑到多少。单独设了帧率上限的游戏，按它自己的上限来。");

    /// <summary>What is said where the default control preset gives the picture a shape of its own.</summary>
    public static string ShapeOfThePreset => UiLanguage.Pick(
        "Games with the default control preset take the picture's shape from it, not the aspect ratio here.",
        "默认的操作预设自带画面比例，用它的游戏按预设来，不看这里的“画面比例”。");

    /// <summary>What the page of the heat says of when the frame rate changes.</summary>
    public static string HeatComesAndGoes => UiLanguage.Pick(
        "It goes down as soon as the phone gets warm, and up again when the phone has been cooler for a minute.",
        "手机变热时马上降，凉下来一分钟后再升回去。");

    /// <summary>How the two points of Custom are changed.</summary>
    public static string MoveThePoints => UiLanguage.Pick(
        "Drag the two points up or down, or use the buttons below the chart.",
        "上下拖动两个点，或者点图下面的加减号。");

    /// <summary>The place of a cool phone below the chart.</summary>
    public static string Cool => UiLanguage.Pick("Cool", "不热");

    /// <summary>The place of a hot phone below the chart.</summary>
    public static string Hot => UiLanguage.Pick("Hot", "发烫");

    /// <summary>
    /// The chart in words. It says "about", because a cap is the step nearest to a point, which in Custom may lie
    /// between two.
    /// </summary>
    /// <param name="cool">The point of a cool phone, in frames per second.</param>
    /// <param name="hot">That of a hot one.</param>
    /// <returns>The text.</returns>
    public static string HeatInWords(int cool, int hot) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"At most about {cool} fps when cool, and about {hot} fps when hot"),
        string.Create(CultureInfo.InvariantCulture, $"不热时最多约 {cool} 帧，发烫时最多约 {hot} 帧"));

    /// <summary>The heading over the controls and the language.</summary>
    public static string ControlsAndLanguage => UiLanguage.Pick("Controls and language", "操作和语言");

    /// <summary>The heading over the settings that are seldom changed.</summary>
    public static string Advanced => UiLanguage.Pick("Advanced", "高级");

    /// <summary>The entry that leaves a setting unset.</summary>
    public static string Automatic => UiLanguage.Pick("Automatic", "自动");

    /// <summary>The value of a row that is not set, where the row says what that is now.</summary>
    /// <param name="value">The value that the app takes by itself.</param>
    /// <returns>The text.</returns>
    public static string AutomaticNow(string value) => UiLanguage.Pick($"Automatic: {value}", $"自动：{value}");

    /// <summary>What that entry means.</summary>
    /// <param name="value">The value that the app takes by itself.</param>
    /// <returns>The text.</returns>
    public static string AutomaticExplained(string value) => UiLanguage.Pick(
        $"The recommended one for tested games, \"{value}\" for the others",
        $"测过的游戏用推荐的，其他是“{value}”");

    /// <summary>The row of how exactly the programs are run.</summary>
    public static string HowProgramsRun => UiLanguage.Pick("How programs run", "运行方式");

    /// <summary>The exact and slower way.</summary>
    public static string Safe => UiLanguage.Pick("Safe", "稳妥");

    /// <summary>The faster way.</summary>
    public static string Faster => UiLanguage.Pick("Faster", "更快");

    /// <summary>What the faster way costs.</summary>
    public static string FasterExplained => UiLanguage.Pick("Some programs fail with it", "有些程序会出错");

    /// <summary>The row of the memory for translated code.</summary>
    public static string TranslationMemory => UiLanguage.Pick("Translation memory", "翻译内存");

    /// <summary>What leaving that memory automatic means.</summary>
    public static string UsuallyRight => UiLanguage.Pick("Usually right", "一般不用改");

    /// <summary>The row of the Windows files that a program sees.</summary>
    public static string WindowsFiles => UiLanguage.Pick("Windows files", "系统环境");

    /// <summary>The Windows files that all programs share.</summary>
    public static string Shared => UiLanguage.Pick("Shared", "共用");

    /// <summary>Windows files of a program's own.</summary>
    public static string ItsOwn => UiLanguage.Pick("Its own", "单独一份");

    /// <summary>When those help, and what they cost.</summary>
    public static string ItsOwnExplained => UiLanguage.Pick(
        "When programs disturb one another. About 700 MB more for each",
        "程序互相影响时用，每个多占约 700 MB");

    /// <summary>Whom the advanced settings of the defaults reach.</summary>
    public static string AdvancedExplained => UiLanguage.Pick(
        "For tested games the recommended values come first. A program that has been started stays with its Windows files, and so do its saves.",
        "测过的游戏先用推荐的，再看这里。开始过的程序会留在原来的系统环境里，存档也在那里。");

    /// <summary>When a change of those reaches them.</summary>
    public static string ChangeReachesAll => UiLanguage.Pick(
        "A change here counts for every program without a setting of its own, from its next start.",
        "改这里，会影响所有没有单独设定的程序，下次开始时生效。");

    /// <summary>The row of a title that opens its advanced settings, and that page's heading.</summary>
    public static string AdvancedSettings => UiLanguage.Pick("Advanced", "高级设定");

    /// <summary>The heading over those settings.</summary>
    public static string Compatibility => UiLanguage.Pick("Compatibility", "兼容");

    /// <summary>When to touch them.</summary>
    public static string ChangeOnlyWhenItFails => UiLanguage.Pick(
        "Change these only when the program does not open or fails.",
        "程序打不开或者出错时再改。");

    /// <summary>The heading of the question before a started program's Windows files are changed.</summary>
    public static string ChangeFilesQuestion => UiLanguage.Pick("Change its Windows files?", "换一个系统环境？");

    /// <summary>What the change does to the saves.</summary>
    public static string SavesStay => UiLanguage.Pick(
        "Its saves stay in the old ones, and the program does not see them any more. Change back, and they are there again.",
        "它的存档会留在原来的环境里，换过去以后看不到。换回来就又有了。");

    /// <summary>The button that changes them.</summary>
    public static string Change => UiLanguage.Pick("Change", "换");
}
