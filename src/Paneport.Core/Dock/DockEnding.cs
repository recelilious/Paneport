// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Sessions;

namespace Paneport.Core.Dock;

/// <summary>
/// How a Dock session ended, and which code the player's message comes from
/// (<c>docs/design/dock-host.md</c> section 6).
/// </summary>
/// <remarks>
/// Once a process of the title has run, the exit of the title's last process counts, and the Dock
/// host's own code, which the fork sets when it ends it, means nothing. Before that the Dock host's
/// code counts, unless the player stopped the session.
/// </remarks>
/// <param name="PlayerStopped">Whether the player stopped the session from the menu.</param>
/// <param name="TitleRan">Whether a process of the title ran.</param>
/// <param name="TitleExitCode">The exit code of the title's process that ended last, or null when none ended.</param>
/// <param name="HostExitCode">The exit code of the Dock host, or null when its end was not reported.</param>
/// <param name="HostEndedFirst">Whether the Dock host ended while a process of the title ran.</param>
/// <param name="SessionStatus">The status of the session's end, 0 for an ordinary one.</param>
public sealed record DockEnding(
    bool PlayerStopped, bool TitleRan, long? TitleExitCode, long? HostExitCode, bool HostEndedFirst, long SessionStatus)
{
    /// <summary>Gets the exit code that counts, which the session's record names, or null for none.</summary>
    public long? ExitCode => PlayerStopped ? null : TitleRan ? TitleExitCode : HostExitCode;

    /// <summary>Says to the player how the session ended.</summary>
    /// <returns>The text, without the request to open Paneport again, which the relaunch prompt adds.</returns>
    public string Describe()
    {
        if (!TitleRan)
        {
            return PlayerStopped ? DockTexts.Quit
                : HostExitCode is { } hostCode ? DockTexts.DescribeExit(hostCode)
                : SessionText();
        }

        var ending = PlayerStopped ? DockTexts.Quit
            : TitleExitCode is { } code ? GameSessionController.ExitMessage(code)
            : SessionText();
        return HostEndedFirst ? ending + Environment.NewLine + DockTexts.HostEndedFirst : ending;
    }

    private string SessionText() => SessionStatus == 0
        ? "The Windows session ended."
        : string.Create(CultureInfo.InvariantCulture, $"The Windows session ended with status {SessionStatus}.");
}
