// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Texts;

/// <summary>
/// The texts of the native pages: the shelf, the search, the download strip and the frame around them
/// (<c>docs/design/native-pages.md</c>). A sentence that another page already says comes from its table.
/// </summary>
public static class ShelfTexts
{
    /// <summary>The first group of the shelf.</summary>
    public static string GroupOnDevice => UiLanguage.Pick("On this iPhone", "手机里的");

    /// <summary>The second group of the shelf.</summary>
    public static string GroupNotDownloaded => UiLanguage.Pick("Not downloaded yet", "还没下载好的");

    /// <summary>The line under the heading once a game can start at once.</summary>
    public static string ReadyToPlay => UiLanguage.Pick("Ready to play", "已准备好，可以直接玩");

    /// <summary>The line under the heading while a start has to prepare first.</summary>
    public static string FirstStartPrepares => UiLanguage.Pick(
        "The first start takes a few seconds to prepare",
        "第一次开始时会准备几秒");

    /// <summary>The line under the heading after a failure that only a new launch cures.</summary>
    public static string ReopenToPlay => UiLanguage.Pick("Close and reopen Paneport to play", "要重新打开 Paneport 才能玩");

    /// <summary>The button that starts a title.</summary>
    public static string Start => UiLanguage.Pick("Start", "开始");

    /// <summary>The button that updates a title.</summary>
    public static string Update => UiLanguage.Pick("Update", "更新");

    /// <summary>The button that downloads a title.</summary>
    public static string Download => UiLanguage.Pick("Download", "下载");

    /// <summary>The button that resumes a paused download.</summary>
    public static string Resume => UiLanguage.Pick("Resume", "继续");

    /// <summary>The button that tries a failed download again.</summary>
    public static string TryAgain => UiLanguage.Pick("Try again", "重试");

    /// <summary>What a screen reader says for <see cref="Start"/>.</summary>
    public static string StartOf(string name) => UiLanguage.Pick($"Start {name}", $"开始玩 {name}");

    /// <summary>What a screen reader says for <see cref="Update"/>.</summary>
    public static string UpdateOf(string name) => UiLanguage.Pick($"Update {name}", $"更新 {name}");

    /// <summary>What a screen reader says for <see cref="Download"/>.</summary>
    public static string DownloadOf(string name) => UiLanguage.Pick($"Download {name}", $"下载 {name}");

    /// <summary>What a screen reader says for <see cref="Resume"/>.</summary>
    public static string ResumeOf(string name) => UiLanguage.Pick($"Resume the download of {name}", $"继续下载 {name}");

    /// <summary>What a screen reader says for <see cref="TryAgain"/>.</summary>
    public static string TryAgainOf(string name) =>
        UiLanguage.Pick($"Try the download of {name} again", $"重试下载 {name}");

    /// <summary>What a screen reader says for a percentage that opens the Downloads page.</summary>
    public static string PercentOf(string name, int percent) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{name}, {percent}%. Opens Downloads."),
        string.Create(CultureInfo.InvariantCulture, $"{name}，{percent}%。打开“下载”页。"));

    /// <summary>A title that was last played today.</summary>
    public static string PlayedToday => UiLanguage.Pick("Played today", "今天玩过");

    /// <summary>A title that was last played yesterday.</summary>
    public static string PlayedYesterday => UiLanguage.Pick("Played yesterday", "昨天玩过");

    /// <summary>A title that was last played earlier this week.</summary>
    public static string PlayedOnWeekday(DayOfWeek day) => UiLanguage.Pick(
        $"Played on {EnglishDay(day)}",
        $"{ChineseDay(day)}玩过");

    /// <summary>A title that was last played earlier this year.</summary>
    public static string PlayedOnDate(int day, int month) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Played on {day} {EnglishMonth(month)}"),
        string.Create(CultureInfo.InvariantCulture, $"{month} 月 {day} 日玩过"));

    /// <summary>A title that was last played in another year.</summary>
    public static string PlayedOnDateOfYear(int day, int month, int year) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Played on {day} {EnglishMonth(month)} {year}"),
        string.Create(CultureInfo.InvariantCulture, $"{year} 年 {month} 月 {day} 日玩过"));

    /// <summary>A title that was never played.</summary>
    public static string NotPlayedYet => UiLanguage.Pick("Not played yet", "还没玩过");

    /// <summary>A title with a known update.</summary>
    public static string UpdateAvailable => UiLanguage.Pick("Update available", "有更新");

    /// <summary>A title whose update runs.</summary>
    public static string Updating => UiLanguage.Pick("Updating", "正在更新");

    /// <summary>The line of a program that the player added from a file.</summary>
    public static string AddedLine(string line) => Joined(UiLanguage.Pick("From a file", "从文件添加"), line);

    /// <summary>Two parts of one line.</summary>
    internal static string Joined(string first, string second) => $"{first} · {second}";

    /// <summary>An added program whose folder is gone.</summary>
    public static string FilesMissing => UiLanguage.Pick("Its files are missing", "文件不见了");

    /// <summary>The time left below one minute.</summary>
    public static string LessThanAMinuteLeft => UiLanguage.Pick("Less than a minute left", "不到 1 分钟");

    /// <summary>The time left below one hour.</summary>
    public static string MinutesLeft(int minutes) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{Count(minutes, "minute")} left"),
        string.Create(CultureInfo.InvariantCulture, $"还要 {minutes} 分钟"));

    /// <summary>The time left in whole hours.</summary>
    public static string HoursLeft(int hours) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{Count(hours, "hour")} left"),
        string.Create(CultureInfo.InvariantCulture, $"还要 {hours} 小时"));

    /// <summary>The time left in hours and minutes.</summary>
    public static string HoursAndMinutesLeft(int hours, int minutes) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{Count(hours, "hour")} {Count(minutes, "minute")} left"),
        string.Create(CultureInfo.InvariantCulture, $"还要 {hours} 小时 {minutes} 分钟"));

    /// <summary>The button and menu that add titles.</summary>
    public static string Add => UiLanguage.Pick("Add", "添加");

    /// <summary>The menu entry that looks for a Steam game to download.</summary>
    public static string GetFromSteam => UiLanguage.Pick("Get from Steam", "从 Steam 下载");

    /// <summary>The menu entry and button that add a program.</summary>
    public static string AddFromFile => UiLanguage.Pick("Add a program from a file", "从文件添加程序");

    /// <summary>The menu of the view and the source.</summary>
    public static string ViewAndSource => UiLanguage.Pick("View and source", "显示方式和来源");

    /// <summary>The shelf as a list.</summary>
    public static string ViewList => UiLanguage.Pick("List", "列表");

    /// <summary>The shelf as covers.</summary>
    public static string ViewCovers => UiLanguage.Pick("Covers", "封面");

    /// <summary>Titles of every source.</summary>
    public static string AllSources => UiLanguage.Pick("All sources", "全部来源");

    /// <summary>Steam titles only.</summary>
    public static string SteamOnly => UiLanguage.Pick("Steam only", "只看 Steam");

    /// <summary>Added programs only.</summary>
    public static string FilesOnly => UiLanguage.Pick("From files only", "只看从文件添加的");

    /// <summary>The switch that lists tools and soundtracks too.</summary>
    public static string ShowTools => UiLanguage.Pick("Show tools and soundtracks too", "也显示工具和原声");

    /// <summary>The heading of the empty shelf.</summary>
    public static string NothingHere => UiLanguage.Pick("Nothing here yet", "书架还是空的");

    /// <summary>The sentence of the empty shelf for a player who is not signed in.</summary>
    public static string NothingHereSignIn => UiLanguage.Pick(
        "Sign in to Steam to see your games, or add a program from a file.",
        "登录 Steam 就能看到你的游戏，也可以从文件添加程序。");

    /// <summary>The heading of a shelf that only the chosen source empties.</summary>
    public static string NothingFromSource => UiLanguage.Pick("Nothing from this source", "这个来源还没有内容");

    /// <summary>The added programs could not be read; it stands below the list or on the empty shelf.</summary>
    public static string ProgramsNotListed => UiLanguage.Pick(
        "The programs from files could not be listed. Pull down to try again.",
        "没能列出从文件添加的程序，下拉可以再试一次。");

    /// <summary>The button that chooses every source again.</summary>
    public static string ShowEverything => UiLanguage.Pick("Show everything", "显示全部");

    /// <summary>The search tab and its page.</summary>
    public static string Search => UiLanguage.Pick("Search", "搜索");

    /// <summary>The empty search field.</summary>
    public static string SearchPrompt => UiLanguage.Pick("Game or program", "游戏或程序名");

    /// <summary>The scope of every title.</summary>
    public static string ScopeAll => UiLanguage.Pick("All", "全部");

    /// <summary>The scope of the titles on the phone.</summary>
    public static string ScopeOnDevice => UiLanguage.Pick("On this iPhone", "手机里");

    /// <summary>The scope of the titles that are not downloaded.</summary>
    public static string ScopeNotDownloaded => UiLanguage.Pick("Not downloaded", "还没下载");

    /// <summary>The search found nothing.</summary>
    public static string NothingFound(string text) =>
        UiLanguage.Pick($"Nothing found for \"{text}\"", $"没有找到“{text}”");

    /// <summary>A scope of the search that holds no title, before anything is typed.</summary>
    public static string NothingInScope => UiLanguage.Pick("Nothing here yet", "这里还没有内容");

    /// <summary>The heading of the alert after a refused download.</summary>
    public static string NotDownloadedTitle => UiLanguage.Pick("Not downloaded", "没能下载");

    /// <summary>The heading of the alert after a refused update.</summary>
    public static string NotUpdatedTitle => UiLanguage.Pick("Not updated", "没能更新");

    /// <summary>The button that closes an alert.</summary>
    public static string Ok => UiLanguage.Pick("OK", "好");

    /// <summary>The tab of the files.</summary>
    public static string Files => UiLanguage.Pick("Files", "文件");

    /// <summary>A page that is not built yet.</summary>
    public static string ComesLater => UiLanguage.Pick("This page comes later.", "这一页还没做好。");

    private static string Count(int count, string unit) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {unit}{(count == 1 ? string.Empty : "s")}");

    private static string EnglishDay(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => "Monday",
        DayOfWeek.Tuesday => "Tuesday",
        DayOfWeek.Wednesday => "Wednesday",
        DayOfWeek.Thursday => "Thursday",
        DayOfWeek.Friday => "Friday",
        DayOfWeek.Saturday => "Saturday",
        _ => "Sunday",
    };

    private static string ChineseDay(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => "周一",
        DayOfWeek.Tuesday => "周二",
        DayOfWeek.Wednesday => "周三",
        DayOfWeek.Thursday => "周四",
        DayOfWeek.Friday => "周五",
        DayOfWeek.Saturday => "周六",
        _ => "周日",
    };

    // A number that is no month is written as it is.
    private static string EnglishMonth(int month) => month switch
    {
        1 => "January",
        2 => "February",
        3 => "March",
        4 => "April",
        5 => "May",
        6 => "June",
        7 => "July",
        8 => "August",
        9 => "September",
        10 => "October",
        11 => "November",
        12 => "December",
        _ => month.ToString(CultureInfo.InvariantCulture),
    };
}
