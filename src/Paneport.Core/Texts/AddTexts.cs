// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Texts;

/// <summary>The texts of the page that adds a program from files, and why an import is refused.</summary>
public static class AddTexts
{
    /// <summary>The page's heading.</summary>
    public static string Header => UiLanguage.Pick("Add a game", "从文件添加程序");

    /// <summary>How to bring a game in.</summary>
    public static string Introduction => UiLanguage.Pick(
        "Choose the folder of a Windows game. You can also copy a folder into Paneport's Import folder with the Files app.",
        "选择一个 Windows 游戏的文件夹。也可以用“文件”应用把文件夹拷进 Paneport 的 Import 文件夹。");

    /// <summary>How to bring a game in, where a zip in the Import folder can be unpacked.</summary>
    public static string IntroductionWithZips => UiLanguage.Pick(
        "Choose the folder of a Windows game. You can also copy a folder or a zip into Paneport's Import folder with the Files app.",
        "选择一个 Windows 游戏的文件夹。也可以用“文件”应用把文件夹或 zip 压缩包拷进 Paneport 的 Import 文件夹。");

    /// <summary>The button that opens the folder picker.</summary>
    public static string ChooseFolder => UiLanguage.Pick("Choose a folder", "选择文件夹");

    /// <summary>The heading over the folders that wait.</summary>
    public static string Waiting => UiLanguage.Pick("Waiting in the Import folder", "Import 文件夹里的内容");

    /// <summary>Said when no folder waits.</summary>
    public static string NoneWaiting => UiLanguage.Pick("No folder waits there.", "里面还没有文件夹。");

    /// <summary>Said when neither a folder nor a zip waits.</summary>
    public static string NothingWaiting => UiLanguage.Pick("Nothing waits there.", "里面还没有东西。");

    /// <summary>The box of the program's name.</summary>
    public static string NameInLibrary => UiLanguage.Pick("Name in the library", "在书架上叫什么");

    /// <summary>The button that imports.</summary>
    public static string AddToLibrary => UiLanguage.Pick("Add to the library", "添加到书架");

    /// <summary>The button that opens the new title's page.</summary>
    public static string OpenGamePage => UiLanguage.Pick("Open the game's page", "打开它的页面");

    /// <summary>While the files are moved.</summary>
    public static string Moving => UiLanguage.Pick("Moving the game's files.", "正在移动游戏文件。");

    /// <summary>While the files are copied.</summary>
    public static string Copying => UiLanguage.Pick(
        "Copying the game's files. Keep Paneport open until it is done.",
        "正在拷贝游戏文件。拷完之前别关掉 Paneport。");

    /// <summary>After an import.</summary>
    public static string Added(string name) => UiLanguage.Pick($"{name} is in the library.", $"{name} 已经在书架上了。");

    /// <summary>After a cancelled import.</summary>
    public static string Cancelled => UiLanguage.Pick(
        "The import was cancelled. Nothing was added.",
        "已取消，什么都没有添加。");

    /// <summary>An import that failed, with the kind of failure.</summary>
    public static string ImportFailed(string type) => UiLanguage.Pick(
        $"The import failed ({type}).",
        $"没能添加（{type}）。");

    /// <summary>While the folder is read.</summary>
    public static string ReadingFolder => UiLanguage.Pick("Reading the folder.", "正在读取文件夹。");

    /// <summary>The chosen folder does not fit.</summary>
    public static string NotEnoughSpaceForGame => UiLanguage.Pick(
        "There is not enough free space for this game.",
        "剩余空间放不下这个游戏。");

    /// <summary>A folder that could not be read.</summary>
    public static string FolderUnreadable(string type) => UiLanguage.Pick(
        $"The folder could not be read ({type}).",
        $"没能读取这个文件夹（{type}）。");

    /// <summary>The folder's size.</summary>
    public static string SizeIs(long megabytes) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Size: {megabytes} MB."),
        string.Create(CultureInfo.InvariantCulture, $"大小：{megabytes} MB。"));

    /// <summary>The free space.</summary>
    public static string FreeSpaceIs(long megabytes) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Free space: {megabytes} MB."),
        string.Create(CultureInfo.InvariantCulture, $"剩余空间：{megabytes} MB。"));

    /// <summary>The import moves the files.</summary>
    public static string FilesAreMoved => UiLanguage.Pick(
        "The files are moved into the library.",
        "这些文件会移到书架里。");

    /// <summary>The import copies the files.</summary>
    public static string FilesAreCopied => UiLanguage.Pick(
        "The files are copied into the library.",
        "这些文件会拷贝到书架里。");

    /// <summary>The compatibility records know one of the programs.</summary>
    public static string RecordMatches => UiLanguage.Pick(
        "A reviewed record matches one of these programs.",
        "其中一个程序有核对过的记录。");

    /// <summary>A title whose files or record are gone.</summary>
    public static string FilesMissing => UiLanguage.Pick(
        "The game's files or its record are missing. Remove it and import it again.",
        "游戏文件或它的记录不见了。把它删除，再重新添加。");

    /// <summary>A chosen program that is not there.</summary>
    public static string NotAmongFiles => UiLanguage.Pick(
        "That program is not among the game's files.",
        "游戏文件里没有这个程序。");

    /// <summary>A file system failure.</summary>
    public static string ReadWriteFailed(string type) => UiLanguage.Pick(
        $"The files could not be read or written ({type}).",
        $"文件没能读写（{type}）。");

    /// <summary>The chosen folder is gone.</summary>
    public static string FolderGone => UiLanguage.Pick("The folder is not there any more.", "这个文件夹已经不在了。");

    /// <summary>A folder that holds more than one game.</summary>
    public static string ChooseOneGame => UiLanguage.Pick(
        "Choose the folder of one game, such as a folder inside Documents/Import.",
        "选单个游戏的文件夹，比如 Documents/Import 里面的某个文件夹。");

    /// <summary>A folder without a program.</summary>
    public static string NoProgramInFolder => UiLanguage.Pick(
        "The folder holds no Windows program (.exe).",
        "这个文件夹里没有 Windows 程序（.exe）。");

    /// <summary>No name was given.</summary>
    public static string NameNeeded => UiLanguage.Pick("Give the game a name.", "给游戏起个名字。");

    /// <summary>The copy does not fit.</summary>
    public static string NotEnoughSpaceToCopy => UiLanguage.Pick(
        "There is not enough free space to copy the game.",
        "剩余空间不够，没法拷贝这个游戏。");

    /// <summary>The game was added before.</summary>
    public static string AlreadyInLibrary => UiLanguage.Pick(
        "This game is already in the library. To add another copy, remove the one in the library first.",
        "这个游戏已经在书架上了。要再添加一份，得先删掉书架上的这个。");
}
