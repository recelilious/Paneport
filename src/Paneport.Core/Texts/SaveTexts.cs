// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Texts;

/// <summary>The texts of the game saves and of their export.</summary>
public static class SaveTexts
{
    /// <summary>The section's heading.</summary>
    public static string Heading => UiLanguage.Pick("Game saves", "游戏存档");

    /// <summary>Where saves are and that they are not backed up.</summary>
    public static string Notice => UiLanguage.Pick(
        "The save files of your games are kept inside Paneport and are not backed up. If you delete Paneport or lose this device, they are lost.",
        "游戏存档保存在 Paneport 里面，不会备份。删除 Paneport 或丢了这台设备，存档就没了。");

    /// <summary>What the export does, and which saves it leaves out.</summary>
    public static string ExportExplained => UiLanguage.Pick(
        "Export copies what your games saved, in the Windows user folder, in their own folders, in the registry and in the shared folders of Windows, to the Saves folder of Paneport in the Files app. A copy there can go into your device backup, or you can move it elsewhere. Saves in other places are not copied. Saves that were already in a game's folder when you added it are not copied either. An export can also hold the sign-in of another game launcher, so do not give the whole folder to others.",
        "导出会把游戏存在 Windows 用户文件夹、自己的文件夹、注册表和 Windows 公用文件夹里的内容拷到“文件”应用里 Paneport 的 Saves 文件夹。放在那里的副本能进设备备份，也可以挪到别处。其他地方的存档不会拷贝。添加游戏时就在游戏文件夹里的存档也不会拷贝。导出的内容里可能有其他游戏平台的登录信息，不要整个发给别人。");

    /// <summary>While the saves are copied.</summary>
    public static string Copying => UiLanguage.Pick("Copying the saves.", "正在拷贝存档。");

    /// <summary>After a cancelled export.</summary>
    public static string Cancelled => UiLanguage.Pick(
        "The export was cancelled. Nothing was added to the Saves folder.",
        "已取消导出，Saves 文件夹里没有增加内容。");

    /// <summary>An export that failed, with the kind of failure.</summary>
    public static string NotExportedWithType(string type) => UiLanguage.Pick(
        $"The saves could not be exported ({type}).",
        $"存档没能导出（{type}）。");

    /// <summary>An export that failed.</summary>
    public static string NotExported => UiLanguage.Pick("The saves could not be exported.", "存档没能导出。");

    /// <summary>There is no save.</summary>
    public static string NothingToExport => UiLanguage.Pick(
        "There are no game saves to export yet.",
        "还没有可以导出的存档。");

    /// <summary>The export of one title made no folder.</summary>
    public static string NothingOfTitle => UiLanguage.Pick("There is nothing to export.", "没有可以导出的。");

    /// <summary>The export of one title found nothing to copy in the title's own folder.</summary>
    public static string NothingNew => UiLanguage.Pick(
        "Paneport found nothing new in this game's folder.",
        "这个游戏的文件夹里没有找到新的文件。");

    /// <summary>What the export of an added game leaves out, and the way to it.</summary>
    public static string OldSavesStay => UiLanguage.Pick(
        "Saves that were there when you added the game are not exported. You can share them from the Files page.",
        "添加游戏时就在里面的存档不会导出，可以在“文件”页里自己共享出来。");

    /// <summary>A game started or ended while the export ran.</summary>
    public static string PlayedMeanwhile => UiLanguage.Pick(
        "A game was running during the export, so its newest saves may be missing.",
        "导出时有游戏在运行，它最新的存档可能没有带上。");

    /// <summary>Registry files, keys or values could not be read.</summary>
    public static string RegistryNotRead => UiLanguage.Pick(
        "Some registry entries could not be read and were not copied.",
        "注册表里有些内容读不出来，没有拷贝。");

    /// <summary>The games of whose folder nothing or not all that they wrote was taken, with their names already joined.</summary>
    /// <param name="names">The names.</param>
    /// <param name="canBeShared">Whether the Files page can share their files, which it cannot for a Steam game.</param>
    public static string GamesNotRead(string names, bool canBeShared) => UiLanguage.Pick(
        $"Not everything was copied from the folder of these games: {names}. Paneport could not tell their saves from the other files."
            + (canBeShared ? " You can share them from the Files page." : string.Empty),
        $"这些游戏的文件夹没有全部拷贝：{names}。Paneport 分不清里面哪些是存档"
            + (canBeShared ? "，可以在“文件”页里自己共享出来。" : "。"));

    /// <summary>Where to find the export.</summary>
    public static string OpenFiles => UiLanguage.Pick(
        "Open the Files app and look in Paneport, in the Saves folder.",
        "打开“文件”应用，在 Paneport 的 Saves 文件夹里查看。");

    /// <summary>The export does not fit.</summary>
    public static string NotEnoughSpace => UiLanguage.Pick(
        "There is not enough free space to export the saves.",
        "剩余空间不够，没法导出存档。");

    /// <summary>An export that stopped part way.</summary>
    public static string OthersFailed(string type, string counts) => UiLanguage.Pick(
        $"The saves could not be exported ({type}). {counts}; the export of the others failed.",
        $"存档没能全部导出（{type}）。{counts}，其余的没导出。");

    /// <summary>What an export wrote: the folders, the files and their size.</summary>
    public static string Exported(int folders, int files, string size) => UiLanguage.Pick(
        $"Exported {Counted(folders, "folder")}: {Counted(files, "file")}, {size}.",
        string.Create(CultureInfo.InvariantCulture, $"导出了 {folders} 个文件夹，共 {files} 个文件，{size}。"));

    /// <summary>The links that an export left out.</summary>
    public static string LinksNotCopied(int links) => UiLanguage.Pick(
        $"{Counted(links, "link")} {(links == 1 ? "was" : "were")} not copied.",
        string.Create(CultureInfo.InvariantCulture, $"有 {links} 个链接没有拷贝。"));

    /// <summary>
    /// The files of games that look changed, or that lie among others that were put aside, and stayed in the app
    /// because they are too large.
    /// </summary>
    public static string LargeFilesStay(int files) => UiLanguage.Pick(
        files == 1
            ? "1 large file of a game may have changed and was not copied."
            : string.Create(CultureInfo.InvariantCulture, $"{files} large files of games may have changed and were not copied."),
        string.Create(CultureInfo.InvariantCulture, $"有 {files} 个游戏大文件可能改过，没有拷贝。"));

    /// <summary>How many folders were whole when an export stopped.</summary>
    public static string FoldersWhole(int done, int all) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{done} of {all} folders were already added to the Saves folder and are whole"),
        string.Create(CultureInfo.InvariantCulture, $"{all} 个文件夹里已经有 {done} 个完整地放进了 Saves 文件夹"));

    /// <summary>The button that exports the saves.</summary>
    public static string Export => UiLanguage.Pick("Export saves", "导出存档");

    /// <summary>The button of the question before a removal that exports the title's saves.</summary>
    public static string ExportFirst => UiLanguage.Pick("Export saves first", "先导出存档");

    private static string Counted(int number, string noun) =>
        string.Create(CultureInfo.InvariantCulture, $"{number} {noun}{(number == 1 ? string.Empty : "s")}");
}
