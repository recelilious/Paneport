// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

using Paneport.Core.Dock;
using Paneport.Core.ViewModels;

namespace Paneport.Core.Texts;

/// <summary>What the player reads on the Dock path (<c>docs/design/dock-host.md</c> section 6). No text holds a path, an account name or a value that Valve's client gave.</summary>
public static class DockTexts
{
    /// <summary>A Dock title that can start now.</summary>
    public static string StartsWithSteam => UiLanguage.Pick(
        "Starts with Steam's own software.",
        "通过 Steam 自己的软件启动。");

    /// <summary>A 32-bit title that uses the Steam API.</summary>
    public static string ThirtyBitSteam => UiLanguage.Pick(
        "This is a 32-bit game that needs Steam. Paneport cannot run these yet.",
        "这是一个需要 Steam 的 32 位游戏，Paneport 还运行不了这类游戏。");

    /// <summary>A 32-bit title without the Steam API. Only a launch through Steam refuses it.</summary>
    public static string ThirtyBit => UiLanguage.Pick(
        "Paneport cannot start 32-bit games through Steam yet.",
        "Paneport 还不能通过 Steam 启动 32 位游戏。");

    /// <summary>No sign-in is saved.</summary>
    public static string NotSignedIn => UiLanguage.Pick(
        "Sign in to Steam to play this game.",
        "登录 Steam 才能玩这个游戏。");

    /// <summary>The pin table holds no build.</summary>
    public static string NoSupportedBuild => UiLanguage.Pick(
        "This game needs Steam's own software to run, and this version of Paneport does not support it yet.",
        "这个游戏要靠 Steam 自己的软件才能运行，这个版本的 Paneport 还不支持。");

    /// <summary>What a launch needs could not be read, such as the saved sign-in.</summary>
    public static string CheckFailed => UiLanguage.Pick(
        "Paneport could not check what this game needs. Try again.",
        "没能查出这个游戏需要什么。再试一次。");

    /// <summary>A package does not match its pin.</summary>
    public static string PackagesNotSupported => UiLanguage.Pick(
        "The Steam files that were downloaded are not the ones this version of Paneport supports. Nothing was installed.",
        "下载到的 Steam 文件不是这个版本的 Paneport 支持的那一种，什么都没有安装。");

    /// <summary>A package went away between the check and the unpacking.</summary>
    public static string PackageMissing => UiLanguage.Pick(
        "A part of Steam's software is not on this iPhone any more. Download it again.",
        "Steam 软件的一部分已经不在这台 iPhone 上了。重新下载。");

    /// <summary>The packages are the pinned ones, and this app version cannot use what they hold.</summary>
    public static string ContentNotSupported => UiLanguage.Pick(
        "This version of Paneport cannot use Steam's files. An update of Paneport may be needed.",
        "这个版本的 Paneport 用不了这些 Steam 文件。可能要更新 Paneport。");

    /// <summary>The update server does not have a pinned package any more.</summary>
    public static string NoLongerServed => UiLanguage.Pick(
        "Steam no longer offers the files that this version of Paneport supports. An update of Paneport may be needed.",
        "Steam 已经不再提供这个版本的 Paneport 支持的文件。可能要更新 Paneport。");

    /// <summary>A package could not be fetched or stored.</summary>
    public static string DownloadFailed => UiLanguage.Pick(
        "Steam's software could not be downloaded. Check your connection and the free space, then try again.",
        "Steam 的软件没能下载好。检查网络和剩余空间，再试一次。");

    /// <summary>The download runs.</summary>
    public static string Downloading => UiLanguage.Pick(
        "Downloading Steam's own software.",
        "正在下载 Steam 自己的软件。");

    /// <summary>A launch stopped the download.</summary>
    public static string DownloadStoppedForGame => UiLanguage.Pick(
        "The download stopped because a game starts.",
        "有游戏要启动，下载停下了。");

    /// <summary>The client's files are checked and unpacked before a session.</summary>
    public static string PreparingClient => UiLanguage.Pick("Preparing Steam's files.", "正在准备 Steam 的文件。");

    /// <summary>The client's files could not be prepared.</summary>
    public static string ClientNotPrepared => UiLanguage.Pick(
        "Steam's files could not be prepared.",
        "没能准备好 Steam 的文件。");

    /// <summary>Paneport's own Steam service makes room for Valve's client.</summary>
    public static string SigningOff => UiLanguage.Pick(
        "Making room for Steam's own sign-in.",
        "正在让出位置，好让 Steam 自己登录。");

    /// <summary>Paneport's own Steam service could not make room.</summary>
    public static string SignOffFailed => UiLanguage.Pick(
        "Paneport could not make room for Steam's own sign-in. Try again.",
        "Paneport 没能让出位置给 Steam 自己登录。再试一次。");

    /// <summary>The token did not reach the host.</summary>
    public static string TokenNotHandedOver => UiLanguage.Pick(
        "The saved sign-in could not be handed to Steam's part of this game. Try again.",
        "没能把保存的登录交给游戏里的 Steam 部分。再试一次。");

    /// <summary>The session's library folder or its drive could not be made.</summary>
    public static string DriveNotMade => UiLanguage.Pick(
        "The game's folder could not be made ready for Steam.",
        "没能为 Steam 准备好游戏文件夹。");

    /// <summary>A drive of an earlier Dock session is still in the prefix, so no session starts.</summary>
    public static string DriveNotRemoved => UiLanguage.Pick(
        "What an earlier Steam game left in the Windows files could not be removed, so no game starts. Close Paneport, open it again and try once more.",
        "之前的 Steam 游戏在系统环境里留下的东西删不掉，所以现在任何游戏都不启动。关掉 Paneport 再打开，再试一次。");

    /// <summary>What shows from the start of the session until a process of the title runs.</summary>
    public static string PreparingGame => UiLanguage.Pick("Steam is preparing the game.", "Steam 正在准备游戏。");

    /// <summary>The player stopped the session.</summary>
    public static string Quit => UiLanguage.Pick("The game was quit.", "游戏已退出。");

    /// <summary>The session could not be stopped, so Valve's client may still be signed in.</summary>
    public static string CloseNow => UiLanguage.Pick(
        "The Windows session could not be stopped. Close Paneport now.",
        "Windows 环境停不下来。现在就关掉 Paneport。");

    /// <summary>The Dock host ended before the title did.</summary>
    public static string HostEndedFirst => UiLanguage.Pick(
        "Steam's part of this game stopped while you played. Achievements and online features may be missing from this session.",
        "玩的过程中，游戏里的 Steam 部分停了。这次运行的成就和联网功能可能没有生效。");

    /// <summary>A fault of Paneport's own: codes 64, 65 and 77, and a Dock host that did not start.</summary>
    public static string Fault => UiLanguage.Pick(
        "Paneport could not start Steam's part of this game. This is a fault in Paneport.",
        "没能启动游戏里的 Steam 部分。这是 Paneport 自己的问题。");

    /// <summary>The client's files are damaged.</summary>
    public static string ClientMissing => UiLanguage.Pick(
        "Steam's files are damaged. Paneport will restore them when you start the game again.",
        "Steam 的文件损坏了。下次开始游戏时，Paneport 会把它们恢复好。");

    /// <summary>Steam did not take the saved sign-in.</summary>
    public static string SignInRefused => UiLanguage.Pick(
        "Steam did not accept the saved sign-in. Sign out and sign in again. If this happens again, this game cannot start yet.",
        "Steam 不接受保存的登录。退出登录，再重新登录。如果还是这样，这个游戏暂时启动不了。");

    /// <summary>The account may not play the game.</summary>
    public static string NoLicense => UiLanguage.Pick(
        "Steam says that this account cannot play this game.",
        "Steam 表示这个账号不能玩这个游戏。");

    /// <summary>The account plays somewhere else.</summary>
    public static string InUse => UiLanguage.Pick(
        "Steam says that this account is playing somewhere else. Close that game first, or wait a few minutes.",
        "Steam 表示这个账号正在别处玩游戏。先关掉那边的游戏，或者过几分钟再试。");

    /// <summary>The Steam files on the device are not supported.</summary>
    public static string Unsupported => UiLanguage.Pick(
        "This version of Paneport does not support the Steam files on this iPhone. An update of Paneport may be needed.",
        "这个版本的 Paneport 不支持这台 iPhone 上的 Steam 文件。可能要更新 Paneport。");

    /// <summary>The client could not be loaded.</summary>
    public static string NotLoaded => UiLanguage.Pick("Steam's files could not be loaded.", "Steam 的文件没能加载。");

    /// <summary>Steam did not answer the host.</summary>
    public static string NoAnswer => UiLanguage.Pick(
        "Steam did not answer. Check your connection.",
        "Steam 没有回应。检查网络。");

    /// <summary>Steam could not prepare the game.</summary>
    public static string NotPrepared => UiLanguage.Pick(
        "Steam could not prepare this game for this device.",
        "Steam 没能为这台设备准备好这个游戏。");

    /// <summary>Steam could not start the game.</summary>
    public static string NotLaunched => UiLanguage.Pick("Steam could not start this game.", "Steam 没能启动这个游戏。");

    /// <summary>Any other exit of the host.</summary>
    public static string StoppedUnexpectedly(string code) => UiLanguage.Pick(
        $"Steam's part of this game stopped unexpectedly (exit code {code}).",
        $"游戏里的 Steam 部分意外停止（退出代码 {code}）。");

    /// <summary>The offer to download the packages that are missing.</summary>
    public static string Offer(long bytes) => UiLanguage.Pick(
        $"This game needs Steam's own software. Download it ({LibraryText.Size(bytes)})?",
        $"这个游戏需要 Steam 自己的软件（{LibraryText.Size(bytes)}）。现在下载吗？");

    /// <summary>What a refusal of a package means for the player.</summary>
    /// <param name="refusal">The refusal.</param>
    /// <returns>The text.</returns>
    public static string Describe(ClientPackageRefusal refusal) => refusal switch
    {
        ClientPackageRefusal.NoSupportedBuild or ClientPackageRefusal.UnknownBuild or ClientPackageRefusal.UnknownFile => NoSupportedBuild,
        ClientPackageRefusal.SizeMismatch or ClientPackageRefusal.HashMismatch => PackagesNotSupported,
        ClientPackageRefusal.NotServed => NoLongerServed,
        _ => DownloadFailed,
    };

    /// <summary>What the preparation of the client's files means for the player.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>The text; an empty one when a session may start.</returns>
    public static string Describe(DockClientOutcome outcome) => outcome switch
    {
        DockClientOutcome.Ready => string.Empty,
        DockClientOutcome.PackageMissing => PackageMissing,
        DockClientOutcome.PackagesUnusable => PackagesNotSupported,
        DockClientOutcome.ContentNotSupported => ContentNotSupported,
        _ => ClientNotPrepared,
    };

    /// <summary>
    /// What the exit of the Dock host means for the player, when it ended before any process of the
    /// title ran. The code counts only then (<see cref="DockEnding"/>).
    /// </summary>
    /// <param name="exitCode">The exit code as the host's event carries it.</param>
    /// <returns>The text.</returns>
    public static string DescribeExit(long exitCode) => (DockExitCode)exitCode switch
    {
        DockExitCode.Arguments or DockExitCode.NoToken or DockExitCode.Internal => Fault,
        DockExitCode.ClientMissing => ClientMissing,
        DockExitCode.ClientUnknown or DockExitCode.ClientInterface => Unsupported,
        DockExitCode.ClientLoad or DockExitCode.ClientLoadTimeout => NotLoaded,
        DockExitCode.SignIn => SignInRefused,
        DockExitCode.SignInTimeout or DockExitCode.LicenseTimeout => NoAnswer,
        DockExitCode.NoLicense => NoLicense,
        DockExitCode.InUse => InUse,
        DockExitCode.Prepare or DockExitCode.PrepareTimeout => NotPrepared,
        DockExitCode.Launch or DockExitCode.LaunchTimeout => NotLaunched,
        _ => StoppedUnexpectedly(CodeOf(exitCode)),
    };

    // A Windows status code reads in hexadecimal, as in the message of a Direct game's exit.
    internal static string CodeOf(long code) => code is > 255 or < 0
        ? string.Create(CultureInfo.InvariantCulture, $"0x{unchecked((uint)code):X8}")
        : code.ToString(CultureInfo.InvariantCulture);
}
