// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Launch;

/// <summary>
/// Why a Steam title does not take the Direct path, one line each on its page
/// (docs/design/steam-classification.md section 8).
/// </summary>
public enum SteamLaunchReason
{
    /// <summary>The title is not installed, or a download of it is not finished.</summary>
    NotInstalled,

    /// <summary>An update is pending.</summary>
    UpdatePending,

    /// <summary>The last scan of this run could not read the title's files.</summary>
    FilesUnreadable,

    /// <summary>The title has not been classified yet.</summary>
    NotClassified,

    /// <summary>The title's device entry cannot be read by this build, so the classification is not stored.</summary>
    DeviceEntryRejected,

    /// <summary>
    /// The recorded <c>steamApi</c> is true. With no scan of this run behind it, the record cannot say
    /// whether a finding was certain, so the text says either.
    /// </summary>
    SteamApiFound,

    /// <summary>The Steam API could not be ruled out, such as in a program file that cannot be read.</summary>
    SteamApiNotRuledOut,

    /// <summary>The recorded <c>steamStub</c> is true; as with <see cref="SteamApiFound"/>, found or not ruled out.</summary>
    SteamStubFound,

    /// <summary>A SteamStub wrapper on a program of the title could not be ruled out.</summary>
    SteamStubNotRuledOut,

    /// <summary>No compatibility entry names the program to start.</summary>
    NoMainProgram,

    /// <summary>
    /// There is no compatibility entry, and Steam's launch options leave no program.
    /// </summary>
    NoProgramFromSteam,

    /// <summary>The title uses Steam's Custom Executable Generation.</summary>
    CegYes,

    /// <summary>No reviewed entry says that the title has no CEG, which files cannot show.</summary>
    CegUnknown,

    /// <summary>
    /// What Steam says of the installed build does not rule CEG out, and no reviewed entry speaks.
    /// </summary>
    CegNotRuledOutBySteam,

    /// <summary>
    /// What Steam says of the game is not on the device, and CEG or the program is not known
    /// because of that.
    /// </summary>
    NoSteamFacts,

    /// <summary>The device names another program than the reviewed one, so the reviewed values do not count.</summary>
    OtherProgram,

    /// <summary>The title needs the Dock path, on which Valve's own client starts it.</summary>
    NeedsDockPath,
}
