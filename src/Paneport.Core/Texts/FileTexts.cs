// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Files;

namespace Paneport.Core.Texts;

/// <summary>The texts of the file manager.</summary>
public static class FileTexts
{
    /// <summary>Drive C of the shared prefix.</summary>
    public static string DriveC => UiLanguage.Pick("Drive C", "C 盘");

    /// <summary>The place of <c>Documents/Import/</c>.</summary>
    public static string Imported => UiLanguage.Pick("Imported", "导入的");

    /// <summary>The place of <c>Documents/Saves/</c>.</summary>
    public static string Exported => UiLanguage.Pick("Exported", "导出的");

    /// <summary>The name of a new folder.</summary>
    public static string NewFolder => UiLanguage.Pick("New folder", "新建文件夹");

    /// <summary>Drive C of a title's own prefix.</summary>
    public static string DriveCOf(string title) => UiLanguage.Pick($"Drive C of {title}", $"{title} 的 C 盘");

    /// <summary>A work that would replace program files that Steam installed.</summary>
    public static string ReplacesPrograms(int count) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Program files that Steam installed would be replaced: {count}. They stay as they are."),
        string.Create(CultureInfo.InvariantCulture, $"这会覆盖 {count} 个 Steam 装的程序文件，它们不能改。"));

    /// <summary>A work that the system did not let finish, with the kind of failure.</summary>
    public static string FailedWithType(string type) => UiLanguage.Pick(
        $"This could not be done ({type}).",
        $"没能完成（{type}）。");

    /// <summary>The sentence of a refusal.</summary>
    public static string Refusal(FileProblem problem) => problem switch
    {
        FileProblem.NotThere => UiLanguage.Pick("It is not there any more.", "它已经不在了。"),
        FileProblem.GameRuns => UiLanguage.Pick("Nothing can be changed while a game runs.", "游戏运行时不能改文件。"),
        FileProblem.TitleBusy => UiLanguage.Pick("This title is being updated.", "它正在更新，等更新完再改。"),
        FileProblem.PlaceItself => UiLanguage.Pick("This folder as a whole stays as it is.", "这个文件夹整个不能动。"),
        FileProblem.SteamProgram => UiLanguage.Pick(
            "Steam installed this program file, so it stays as it is.", "这是 Steam 装的程序文件，不能改。"),
        FileProblem.HoldsSteamProgram => UiLanguage.Pick(
            "This folder holds program files that Steam installed, so it stays where it is.",
            "这个文件夹里有 Steam 装的程序文件，整个不能动。"),
        FileProblem.SteamStays => UiLanguage.Pick(
            "Files that Steam installed cannot go there, because other apps can see that folder.",
            "Steam 装的文件不能放到这里，因为别的应用看得到这个文件夹。"),
        FileProblem.SteamNotShared => UiLanguage.Pick(
            "Files that Steam installed cannot be shared.", "Steam 装的文件不能分享。"),
        FileProblem.SystemFolder => UiLanguage.Pick(
            "Windows needs this folder, so it stays where it is.", "Windows 需要这个文件夹，整个不能动。"),
        FileProblem.Reserved => UiLanguage.Pick("Paneport keeps this place for itself.", "这个位置由 Paneport 自己使用。"),
        FileProblem.BadName => UiLanguage.Pick("Windows does not allow this name.", "Windows 不允许这个名字。"),
        FileProblem.NameTaken => UiLanguage.Pick("There is already something with this name.", "已经有同名的东西了。"),
        FileProblem.SameNames => UiLanguage.Pick(
            "Two names differ only in upper and lower case.", "有两个名字只有大小写不同。"),
        FileProblem.IntoItself => UiLanguage.Pick("A folder cannot go into itself.", "文件夹不能放进自己里面。"),
        FileProblem.AlreadyHere => UiLanguage.Pick("It is already in this folder.", "它本来就在这个文件夹里。"),
        FileProblem.NeedsAnswer => UiLanguage.Pick(
            "Some names are there already. Choose to replace them or to keep both.", "有同名的文件，请选替换或保留两份。"),
        FileProblem.FileAndFolder => UiLanguage.Pick(
            "A file and a folder have the same name, so neither can replace the other.",
            "一个文件和一个文件夹同名，不能互相替换。"),
        FileProblem.ReplacesSteamProgram => UiLanguage.Pick(
            "This would replace program files that Steam installed.", "这会覆盖 Steam 装的程序文件。"),
        FileProblem.NoSpace => UiLanguage.Pick("There is not enough free space.", "剩余空间不够。"),
        FileProblem.Changed => UiLanguage.Pick("Something changed meanwhile. Try again.", "这中间有变化，请再试一次。"),
        FileProblem.NothingToShare => UiLanguage.Pick("There is nothing here that can be shared.", "这里没有可以分享的东西。"),
        FileProblem.InsideApp => UiLanguage.Pick("It is already inside Paneport.", "它本来就在 Paneport 里面。"),
        FileProblem.NotArchive => UiLanguage.Pick("This is not a zip archive that can be read.", "这不是能读的 zip 压缩包。"),
        FileProblem.ArchivePath => UiLanguage.Pick(
            "This archive holds a path that leaves its folder.", "这个压缩包里有跑到文件夹外面的路径。"),
        FileProblem.ArchiveLink => UiLanguage.Pick("This archive holds a link.", "这个压缩包里有链接。"),
        FileProblem.ArchivePassword => UiLanguage.Pick(
            "This archive needs a password, which Paneport cannot ask for.", "这个压缩包有密码，打不开。"),
        FileProblem.ArchiveMethod => UiLanguage.Pick(
            "This archive is packed in a way that Paneport cannot read.", "这个压缩包的压缩方式读不了。"),
        FileProblem.ArchiveTooMany => UiLanguage.Pick("This archive holds too many files.", "这个压缩包里的文件太多了。"),
        FileProblem.ArchiveDamaged => UiLanguage.Pick(
            "This archive is damaged: its data is not what it says.", "这个压缩包坏了，内容和它写的对不上。"),
        _ => UiLanguage.Pick("This could not be done.", "没能完成。"),
    };
}
