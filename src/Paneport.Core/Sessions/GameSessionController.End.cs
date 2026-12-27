// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

public sealed partial class GameSessionController
{
    // A program that ran this long did start, whatever Paneport saw of it.
    private static readonly TimeSpan s_surelyRan = TimeSpan.FromMinutes(1);

    // A quit on the Dock path; one on the Direct path sets QuitEnding.
    private bool _playerStopped;

    // Whether the end came while the program was still starting, and whether the host ended the session with a
    // status of its own.
    private bool _endedAtStart;
    private bool _sessionFailed;

    // From when on the program of a Direct launch ran, or null.
    private long? _runningSince;

    /// <summary>
    /// Gets how the session ended, or null before it has. It is set before <see cref="Phase"/> becomes
    /// <see cref="GameLaunchPhase.Ended"/>.
    /// </summary>
    public GameEnd? End { get; private set; }

    /// <summary>
    /// Gets whether the game's own program runs or ran, once <see cref="Phase"/> is
    /// <see cref="GameLaunchPhase.Running"/>. On the Dock path Steam prepares the game first.
    /// </summary>
    internal bool GameRan => _dockRun is not { } run || run.Tracker.TitleRan;

    // Asked before the stop, while a Dock launch still knows whether its title ran. The detail is what to say of an
    // end that is no failure.
    private GameEnd Judge()
    {
        if (_playerStopped || QuitEnding is not null)
        {
            return new(GameEndKind.Ended, null);
        }

        if (_dockRun is { } run ? !run.Tracker.TitleRan : _endedAtStart)
        {
            return new(GameEndKind.NotStarted, null);
        }

        var isUnseen = IsUnseen();
        if (!_sessionFailed && (isUnseen ? ExitCode is 0 : ExitCode is >= 0 and <= 255))
        {
            return new(GameEndKind.Ended, isUnseen ? GameEndTexts.NoPicture : null);
        }

        return new(isUnseen ? GameEndKind.NotStarted : GameEndKind.ClosedByItself, null);
    }

    // Whether the program ended soon and no picture of it was seen. A program that draws with GDI alone reports no
    // present either, so without a picture only the time tells one that was played from one that showed nothing.
    // Without a count of the presents, as on the Dock path, nobody knows whether there was a picture.
    private bool IsUnseen() =>
        _dockRun is null
        && _presentsAtStart is { } start && ReadPresents() is { } now && now <= start
        && (_runningSince is not { } since || _time.GetElapsedTime(since) < s_surelyRan);
}
