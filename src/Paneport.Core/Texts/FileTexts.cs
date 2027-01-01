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

    /// <summary>The tab and the first page of the file manager.</summary>
    public static string Header => UiLanguage.Pick("Files", "文件");

    /// <summary>The row of the titles' folders, and their page.</summary>
    public static string ProgramFolders => UiLanguage.Pick("Program folders", "程序文件夹");

    /// <summary>The group of the drives of the titles that have a prefix of their own.</summary>
    public static string OwnWindowsFiles => UiLanguage.Pick("Own Windows files", "单独的系统环境");

    /// <summary>Stands below the places.</summary>
    public static string NoSecretsHere => UiLanguage.Pick(
        "Your Steam sign-in is not here, and never shows.", "Steam 的登录信息不在这里，也不会显示。");

    /// <summary>The kind of an added title's folder.</summary>
    public static string FromAFile => UiLanguage.Pick("From a file", "从文件添加");

    /// <summary>A folder without entries.</summary>
    public static string EmptyFolder => UiLanguage.Pick("This folder is empty", "这个文件夹是空的");

    /// <summary>Unpacks an archive beside itself.</summary>
    public static string UnzipHere => UiLanguage.Pick("Unzip here", "解压到这里");

    /// <summary>Copies.</summary>
    public static string Copy => UiLanguage.Pick("Copy", "拷贝");

    /// <summary>Moves.</summary>
    public static string Move => UiLanguage.Pick("Move", "移动");

    /// <summary>Renames.</summary>
    public static string Rename => UiLanguage.Pick("Rename", "改名");

    /// <summary>Hands to another app.</summary>
    public static string Share => UiLanguage.Pick("Share", "共享");

    /// <summary>Deletes.</summary>
    public static string Delete => UiLanguage.Pick("Delete", "删除");

    /// <summary>The button that makes or imports something, for who cannot see it.</summary>
    public static string Add => UiLanguage.Pick("Add", "添加");

    /// <summary>Imports from outside the app.</summary>
    public static string Import => UiLanguage.Pick("Import from the Files app", "从“文件”应用导入");

    /// <summary>Begins to tick entries.</summary>
    public static string Select => UiLanguage.Pick("Select", "选择");

    /// <summary>Ends to tick entries.</summary>
    public static string Done => UiLanguage.Pick("Done", "完成");

    /// <summary>Takes the entries back, or ends a work.</summary>
    public static string Cancel => UiLanguage.Pick("Cancel", "取消");

    /// <summary>Puts the held entries into the folder.</summary>
    public static string PutHere => UiLanguage.Pick("Put here", "放到这里");

    /// <summary>Goes on with a name.</summary>
    public static string Ok => UiLanguage.Pick("OK", "好");

    /// <summary>Keeps what is there and what comes.</summary>
    public static string KeepBoth => UiLanguage.Pick("Keep both", "两个都留");

    /// <summary>Replaces what is there.</summary>
    public static string Replace => UiLanguage.Pick("Replace", "替换");

    /// <summary>The heading of a refusal.</summary>
    public static string NotDone => UiLanguage.Pick("Not done", "没有完成");

    /// <summary>The refusal of a work while another one runs.</summary>
    public static string StillWorking => UiLanguage.Pick(
        "Wait until the current work is done.", "请等现在这一步做完。");

    /// <summary>What Delete asks for one entry.</summary>
    public static string DeleteOne(string name) => UiLanguage.Pick($"Delete \"{name}\"?", $"删除“{name}”？");

    /// <summary>What Delete asks for several entries.</summary>
    public static string DeleteMany(int count) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Delete {count} items?"),
        string.Create(CultureInfo.InvariantCulture, $"删除 {count} 项？"));

    /// <summary>What a deletion takes.</summary>
    public static string Gone(int files, string size) => UiLanguage.Pick(
        string.Create(
            CultureInfo.InvariantCulture, $"{files} {(files == 1 ? "file" : "files")}, {size}. This cannot be undone."),
        string.Create(CultureInfo.InvariantCulture, $"一共 {files} 个文件，{size}。删掉以后找不回来。"));

    /// <summary>Before a deletion or a replacement of Windows' files.</summary>
    public static string WindowsFiles => UiLanguage.Pick(
        "These files belong to Windows. Without them no program may open.",
        "这些是 Windows 的文件，删掉以后所有程序都可能打不开。");

    /// <summary>Before a deletion or a replacement of files that Steam installed.</summary>
    public static string SteamFiles => UiLanguage.Pick(
        "Steam installed some of them. The game may not start without them.",
        "里面有 Steam 装的文件，删掉以后游戏可能打不开。");

    /// <summary>Before a move or a new name of Windows' files.</summary>
    public static string WindowsFilesChange => UiLanguage.Pick(
        "These files belong to Windows. If they change, no program may open.",
        "这些是 Windows 的文件，改了以后所有程序都可能打不开。");

    /// <summary>Before a move or a new name of files that Steam installed.</summary>
    public static string SteamFilesChange => UiLanguage.Pick(
        "Steam installed some of them. The game may not start if they change.",
        "里面有 Steam 装的文件，改了以后游戏可能打不开。");

    /// <summary>What a move of one entry of Windows or Steam asks.</summary>
    public static string MoveOne(string name) => UiLanguage.Pick($"Move \"{name}\"?", $"移动“{name}”？");

    /// <summary>What a move of several entries of Windows or Steam asks.</summary>
    public static string MoveMany(int count) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Move {count} items?"),
        string.Create(CultureInfo.InvariantCulture, $"移动 {count} 项？"));

    /// <summary>What a new name of an entry of Windows or Steam asks.</summary>
    public static string RenameOne(string name) => UiLanguage.Pick($"Rename \"{name}\"?", $"给“{name}”改名？");

    /// <summary>What a share of one folder asks when it leaves files out.</summary>
    public static string ShareOne(string name) => UiLanguage.Pick($"Share \"{name}\"?", $"共享“{name}”？");

    /// <summary>What a share of several entries asks when it leaves files out.</summary>
    public static string ShareMany(int count) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Share {count} items?"),
        string.Create(CultureInfo.InvariantCulture, $"共享 {count} 项？"));

    /// <summary>How many files a share leaves out.</summary>
    public static string StaysOut(int files) => UiLanguage.Pick(
        files == 1
            ? "One file stays out, because files that Steam installed cannot be shared."
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{files} files stay out, because files that Steam installed cannot be shared."),
        string.Create(CultureInfo.InvariantCulture, $"里面有 {files} 个文件是 Steam 装的，不能共享，不会带上。"));

    /// <summary>One name is there already.</summary>
    public static string NameThere(string name) => UiLanguage.Pick(
        $"\"{name}\" is there already", $"这里已经有“{name}”");

    /// <summary>Several names are there already.</summary>
    public static string NamesThere(int count) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{count} names are there already"),
        string.Create(CultureInfo.InvariantCulture, $"有 {count} 个同名的"));

    /// <summary>What Replace does with folders.</summary>
    public static string ReplaceJoins(int count) => count == 0
        ? UiLanguage.Pick(
            "Replace joins the folders. No file is there twice.",
            "选“替换”会把两边的文件夹合在一起，没有同名的文件。")
        : UiLanguage.Pick(
            string.Create(
                CultureInfo.InvariantCulture, $"Replace joins the folders and replaces files of the same name ({count})."),
            string.Create(CultureInfo.InvariantCulture, $"选“替换”会合并文件夹，并替换里面同名的 {count} 个文件。"));

    /// <summary>What Replace does with files.</summary>
    public static string ReplacedIsGone(int count) => count == 1
        ? UiLanguage.Pick(
            "With Replace, the file that is here now is gone.",
            "选“替换”，原来的那个就没了。")
        : UiLanguage.Pick(
            string.Create(CultureInfo.InvariantCulture, $"With Replace, the {count} files that are here now are gone."),
            string.Create(CultureInfo.InvariantCulture, $"选“替换”，原来的 {count} 个就没了。"));

    /// <summary>The grey line of a folder.</summary>
    public static string Items(long count) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? "item" : "items")}"),
        string.Create(CultureInfo.InvariantCulture, $"{count} 项"));

    /// <summary>The grey line of a folder that the app cannot look into.</summary>
    public static string CannotBeRead => UiLanguage.Pick("Cannot be read", "读不到");

    /// <summary>The bar of entries that are to be copied.</summary>
    public static string CopyItems(int count) => UiLanguage.Pick("Copy " + Items(count), "拷贝 " + Items(count));

    /// <summary>The bar of entries that are to be moved.</summary>
    public static string MoveItems(int count) => UiLanguage.Pick("Move " + Items(count), "移动 " + Items(count));

    /// <summary>What a work does while the player may still be asked about it.</summary>
    public static string GettingReady => UiLanguage.Pick("Working", "正在处理");

    /// <summary>What a work that runs does.</summary>
    public static string Working(FileWork work) => work switch
    {
        FileWork.Copy => UiLanguage.Pick("Copying", "正在拷贝"),
        FileWork.Move => UiLanguage.Pick("Moving", "正在移动"),
        FileWork.Delete => UiLanguage.Pick("Deleting", "正在删除"),
        FileWork.Import => UiLanguage.Pick("Importing", "正在导入"),
        FileWork.Unzip => UiLanguage.Pick("Unzipping", "正在解压"),
        FileWork.Share => UiLanguage.Pick("Getting ready to share", "正在准备共享"),
        _ => GettingReady,
    };

    /// <summary>What a work that runs does, and how far it is.</summary>
    public static string Working(FileWork work, int percent) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"{Working(work)}, {percent}%"),
        string.Create(CultureInfo.InvariantCulture, $"{Working(work)}，{percent}%"));

    /// <summary>A work that would replace program files that Steam installed.</summary>
    public static string ReplacesPrograms(int count) => UiLanguage.Pick(
        string.Create(CultureInfo.InvariantCulture, $"Program files that Steam installed would be replaced: {count}. They stay as they are."),
        string.Create(CultureInfo.InvariantCulture, $"这会覆盖 {count} 个 Steam 装的程序文件，它们不能改。"));

    /// <summary>A work that the system did not let finish, with the kind of failure.</summary>
    public static string FailedWithType(string type) => UiLanguage.Pick(
        $"This could not be done ({type}).",
        $"没能完成（{type}）。");

    /// <summary>A folder of a Steam title whose download is not finished.</summary>
    public static string DownloadNotFinished => UiLanguage.Pick(
        "A download of this title is not finished. See to it on the title's page first.",
        "它的下载还没完成，先到它的页面处理好。");

    /// <summary>The button below that sentence.</summary>
    public static string OpenItsPage => UiLanguage.Pick("Open its page", "打开它的页面");

    /// <summary>The sentence of a refusal.</summary>
    public static string Refusal(FileProblem problem) => problem switch
    {
        FileProblem.NotThere => UiLanguage.Pick("It is not there any more.", "它已经不在了。"),
        FileProblem.GameRuns => UiLanguage.Pick("Nothing can be changed while a game runs.", "游戏运行时不能改文件。"),
        FileProblem.TitleBusy => UiLanguage.Pick(
            "A download or a removal of this title is not finished. See to it on the title's page first.",
            "它的下载或删除还没完成，先到它的页面处理好。"),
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
            "Files that Steam installed cannot be shared.", "Steam 装的文件不能共享。"),
        FileProblem.SystemFolder => UiLanguage.Pick(
            "Windows needs this folder, so it stays where it is.", "Windows 需要这个文件夹，整个不能动。"),
        FileProblem.Reserved => UiLanguage.Pick("Paneport keeps this place for itself.", "这个位置由 Paneport 自己使用。"),
        FileProblem.SteamConnection => UiLanguage.Pick(
            "steam_appid.txt, steam_api.dll and steam_api64.dll cannot go into a game that Steam installed, because they decide how it connects to Steam.",
            "steam_appid.txt、steam_api.dll 和 steam_api64.dll 不能放进 Steam 装的游戏，因为它们决定游戏怎么连接 Steam。"),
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
        FileProblem.NothingToShare => UiLanguage.Pick("There is nothing here that can be shared.", "这里没有可以共享的东西。"),
        FileProblem.InsideApp => UiLanguage.Pick("It is already inside Paneport.", "它本来就在 Paneport 里面。"),
        FileProblem.NotDownloaded => UiLanguage.Pick(
            "Some of it is only in the cloud. Download it in the Files app first.",
            "里面有还在云端的文件，请先在“文件”应用里下载。"),
        FileProblem.LinksStay => UiLanguage.Pick(
            "This folder holds links, which cannot go there. Copy it instead.",
            "这个文件夹里有链接，不能移到那里，可以改用拷贝。"),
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
