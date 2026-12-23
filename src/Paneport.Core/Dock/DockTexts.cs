// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.ViewModels;

namespace Paneport.Core.Dock;

/// <summary>
/// What the player reads on the Dock path (<c>docs/design/dock-host.md</c> section 6). No text holds
/// a path, an account name or a value that Valve's client gave.
/// </summary>
public static class DockTexts
{
    /// <summary>A Dock title that can start now.</summary>
    public const string StartsWithSteam = "Starts with Steam's own software.";

    /// <summary>A 32-bit title that uses the Steam API.</summary>
    public const string ThirtyBitSteam = "This is a 32-bit game that needs Steam. Paneport cannot run these yet.";

    /// <summary>A 32-bit title without the Steam API. Only a launch through Steam refuses it.</summary>
    public const string ThirtyBit = "Paneport cannot start 32-bit games through Steam yet.";

    /// <summary>No sign-in is saved.</summary>
    public const string NotSignedIn = "Sign in to Steam to play this game.";

    /// <summary>The pin table holds no build.</summary>
    public const string NoSupportedBuild =
        "This game needs Steam's own software to run, and this version of Paneport does not support it yet.";

    /// <summary>What a launch needs could not be read, such as the saved sign-in.</summary>
    public const string CheckFailed = "Paneport could not check what this game needs. Try again.";

    /// <summary>A package does not match its pin.</summary>
    public const string PackagesNotSupported =
        "The Steam files that were downloaded are not the ones this version of Paneport supports. Nothing was installed.";

    /// <summary>A package went away between the check and the unpacking.</summary>
    public const string PackageMissing =
        "A part of Steam's software is not on this iPhone any more. Download it again.";

    /// <summary>The packages are the pinned ones, and this app version cannot use what they hold.</summary>
    public const string ContentNotSupported =
        "This version of Paneport cannot use Steam's files. An update of Paneport may be needed.";

    /// <summary>The update server does not have a pinned package any more.</summary>
    public const string NoLongerServed =
        "Steam no longer offers the files that this version of Paneport supports. An update of Paneport may be needed.";

    /// <summary>A package could not be fetched or stored.</summary>
    public const string DownloadFailed =
        "Steam's software could not be downloaded. Check your connection and the free space, then try again.";

    /// <summary>The download runs.</summary>
    public const string Downloading = "Downloading Steam's own software.";

    /// <summary>A launch stopped the download.</summary>
    public const string DownloadStoppedForGame = "The download stopped because a game starts.";

    /// <summary>The client's files are checked and unpacked before a session.</summary>
    public const string PreparingClient = "Preparing Steam's files.";

    /// <summary>The client's files could not be prepared.</summary>
    public const string ClientNotPrepared = "Steam's files could not be prepared.";

    /// <summary>Paneport's own Steam service makes room for Valve's client.</summary>
    public const string SigningOff = "Making room for Steam's own sign-in.";

    /// <summary>Paneport's own Steam service could not make room.</summary>
    public const string SignOffFailed = "Paneport could not make room for Steam's own sign-in. Try again.";

    /// <summary>The token did not reach the host.</summary>
    public const string TokenNotHandedOver = "The saved sign-in could not be handed to Steam's part of this game. Try again.";

    /// <summary>The session's library folder or its drive could not be made.</summary>
    public const string DriveNotMade = "The game's folder could not be made ready for Steam.";

    /// <summary>A drive of an earlier Dock session is still in the prefix, so no session starts.</summary>
    public const string DriveNotRemoved =
        "What an earlier Steam game left in the Windows files could not be removed, so no game starts. Close Paneport, open it again and try once more.";

    /// <summary>What shows from the start of the session until a process of the title runs.</summary>
    public const string PreparingGame = "Steam is preparing the game.";

    /// <summary>The player stopped the session.</summary>
    public const string Quit = "The game was quit.";

    /// <summary>The session could not be stopped, so Valve's client may still be signed in.</summary>
    public const string CloseNow = "The Windows session could not be stopped. Close Paneport now.";

    /// <summary>The Dock host ended before the title did.</summary>
    public const string HostEndedFirst =
        "Steam's part of this game stopped while you played. Achievements and online features may be missing from this session.";

    /// <summary>A fault of Paneport's own: codes 64, 65 and 77, and a Dock host that did not start.</summary>
    public const string Fault = "Paneport could not start Steam's part of this game. This is a fault in Paneport.";

    private const string Unsupported =
        "This version of Paneport does not support the Steam files on this iPhone. An update of Paneport may be needed.";

    private const string NotLoaded = "Steam's files could not be loaded.";

    private const string NoAnswer = "Steam did not answer. Check your connection.";

    private const string NotPrepared = "Steam could not prepare this game for this device.";

    private const string NotLaunched = "Steam could not start this game.";

    /// <summary>The offer to download the packages that are missing.</summary>
    /// <param name="bytes">Their total size.</param>
    /// <returns>The question.</returns>
    public static string Offer(long bytes) =>
        $"This game needs Steam's own software. Download it ({LibraryText.Size(bytes)})?";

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
        DockExitCode.ClientMissing => "Steam's files are damaged. Paneport will restore them when you start the game again.",
        DockExitCode.ClientUnknown or DockExitCode.ClientInterface => Unsupported,
        DockExitCode.ClientLoad or DockExitCode.ClientLoadTimeout => NotLoaded,
        DockExitCode.SignIn =>
            "Steam did not accept the saved sign-in. Sign out and sign in again. If this happens again, this game cannot start yet.",
        DockExitCode.SignInTimeout or DockExitCode.LicenseTimeout => NoAnswer,
        DockExitCode.NoLicense => "Steam says that this account cannot play this game.",
        DockExitCode.InUse =>
            "Steam says that this account is playing somewhere else. Close that game first, or wait a few minutes.",
        DockExitCode.Prepare or DockExitCode.PrepareTimeout => NotPrepared,
        DockExitCode.Launch or DockExitCode.LaunchTimeout => NotLaunched,
        _ => $"Steam's part of this game stopped unexpectedly (exit code {CodeOf(exitCode)}).",
    };

    // A Windows status code reads in hexadecimal, as in the message of a Direct game's exit.
    internal static string CodeOf(long code) => code is > 255 or < 0
        ? string.Create(CultureInfo.InvariantCulture, $"0x{unchecked((uint)code):X8}")
        : code.ToString(CultureInfo.InvariantCulture);
}
