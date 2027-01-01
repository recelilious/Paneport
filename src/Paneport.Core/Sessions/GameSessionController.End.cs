// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Launch;
using Paneport.Core.Texts;

namespace Paneport.Core.Sessions;

public sealed partial class GameSessionController
{
    // A program that ran this long did start, whatever Paneport saw of it.
    private static readonly TimeSpan s_surelyRan = TimeSpan.FromMinutes(1);

    // A player reads a message box before they tap it away. So where no picture was seen and the program did not
    // end with 0, a likely cause is still named this long after its start.
    private static readonly TimeSpan s_mayHaveBeenReading = TimeSpan.FromMinutes(5);

    // A quit on the Dock path; one on the Direct path sets QuitEnding.
    private bool _playerStopped;

    // Whether the end came while the program was still starting, and whether the host ended the session with a
    // status of its own.
    private bool _endedAtStart;
    private bool _sessionFailed;

    // From when on the program of a Direct launch ran, or null.
    private long? _runningSince;

    // Whether a game that was started without Steam ran and ended soon by itself.
    private bool _endedSoonWithoutSteam;

    /// <summary>
    /// Gets how the session ended, or null before it has. It is set before <see cref="Phase"/> becomes
    /// <see cref="GameLaunchPhase.Ended"/>.
    /// </summary>
    public GameEnd? End { get; private set; }

    /// <summary>
    /// Gets what may have stopped a game that was started without Steam, or null: it ended soon,
    /// was not quit, and no other cause is known (start-without-steam.md section 7). It names a
    /// copy protection that was found, and Steam otherwise, and says where another program can be
    /// chosen. A crash is no such cause, so the words follow those about it. It is a part of
    /// <see cref="Guess"/>, except for a game on a browser engine.
    /// </summary>
    public string? MayNeedSteamNote =>
        _endedSoonWithoutSteam && _withoutSteam is { } start && NoExactCause
            ? UiLanguage.Sentences(
                start.Protection == SteamProtection.Found ? GameEndTexts.MayBeProtected : GameEndTexts.MayNeedSteam,
                start.HasOtherPrograms ? GameEndTexts.AnotherProgram : string.Empty)
            : null;

    // Asked at the end. A program that never ran says nothing of Steam, and neither does a session
    // that the host ended with a status of its own, which is a cause by itself.
    private bool EndedSoonWithoutSteam()
    {
        if (_withoutSteam is null || _playerStopped || QuitEnding is not null || _sessionFailed)
        {
            return false;
        }

        return EndedSoon(_startFailed ? _processes.ProgramExitCode ?? _startExitCode : ExitCode);
    }

    // Whether the program ended soon enough for a likely cause to be named. A program that draws with GDI alone
    // shows no picture either and ends with 0 when it was simply closed, so 0 gets no more time.
    private bool EndedSoon(long? exitCode)
    {
        if (_runningSince is not { } since)
        {
            return exitCode is not null;
        }

        var bound = exitCode is not (null or 0) && SawNoPicture() ? s_mayHaveBeenReading : s_surelyRan;
        return _time.GetElapsedTime(since) < bound;
    }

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
    private bool IsUnseen() =>
        SawNoPicture()
        && (_runningSince is not { } since || _time.GetElapsedTime(since) < s_surelyRan);
}
