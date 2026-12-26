// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

public sealed partial class GameSessionController
{
    // A quit on the Dock path; one on the Direct path sets QuitEnding.
    private bool _playerStopped;

    // Whether the end came while the program was still starting, and whether the host ended the session with a
    // status of its own.
    private bool _endedAtStart;
    private bool _sessionFailed;

    /// <summary>
    /// Gets how the session ended, or null before it has. It is set before <see cref="Phase"/> becomes
    /// <see cref="GameLaunchPhase.Ended"/>.
    /// </summary>
    public GameEnd? End { get; private set; }

    // Asked before the stop, while a Dock launch still knows whether its title ran.
    private GameEndKind EndKind()
    {
        if (_playerStopped || QuitEnding is not null)
        {
            return GameEndKind.Ended;
        }

        // Without a count of the presents, as on the Dock path, nobody knows whether a picture was shown.
        var unseen = _dockRun is { } run
            ? !run.Tracker.TitleRan
            : _endedAtStart || (_presentsAtStart is { } start && ReadPresents() is { } now && now <= start);
        if (unseen)
        {
            return GameEndKind.NotStarted;
        }

        return !_sessionFailed && ExitCode is >= 0 and <= 255 ? GameEndKind.Ended : GameEndKind.ClosedByItself;
    }
}
