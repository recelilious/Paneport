// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Texts;

namespace Paneport.Core.Sessions;

public sealed partial class GameSessionController
{
    // Whether the program ran and nothing of it was seen in the whole session, also where the player
    // ended it: a game without a picture is one that they give up.
    private bool _endedUnseen;

    // Whether a Steam title starts directly with a program that the player chose, and whether it then
    // failed or ended soon.
    private bool _choseProgram;
    private bool _mayBeWrongProgram;

    // Whether the program stands beside a browser engine, and whether the game then did not go well or showed nothing.
    private bool _hasBrowserEngine;
    private bool _engineMayHaveFailed;

    /// <summary>
    /// Gets the graphics API that the game's program names and that Paneport cannot show yet, by the
    /// name that players know, or null, also for a game on a browser engine. It is read before a Direct launch, and it
    /// is likely and not certain (docs/design/pe-classifier.md section 7).
    /// </summary>
    public string? UnsupportedGraphics { get; private set; }

    /// <summary>
    /// Gets what may have been wrong with a game that did not go well, or null (session-flow.md
    /// section 3.3). It is set with <see cref="End"/>. A later line can change it, with a change of
    /// this property, and a cause that becomes known after the end takes it away, with a change of
    /// <see cref="Notice"/>.
    /// </summary>
    public string? Guess
    {
        get
        {
            // The engine is the most likely cause by far, so the others would only send the player to tries in vain.
            var guess = EngineNote ?? UiLanguage.Sentences(
                CannotShowNote ?? string.Empty,
                MayNeedSteamNote ?? MayBeIncompleteNote ?? WrongProgramNote ?? string.Empty);
            return guess.Length > 0 ? guess : null;
        }
    }

    private string? EngineNote => _engineMayHaveFailed && NoExactCause ? GameEndTexts.RunsInABrowser : null;

    private string? CannotShowNote =>
        _endedUnseen && NoExactCause && UnsupportedGraphics is { } graphics ? GameEndTexts.MayUse(graphics) : null;

    private string? WrongProgramNote => _mayBeWrongProgram && NoExactCause ? GameEndTexts.MayBeWrongProgram : null;

    // A crash says that the game failed and not why.
    private bool NoExactCause => Cause is null or { Cause: EndCause.Crash };

    // Read before the start, on a worker thread, since it opens the program and the libraries beside it.
    private async Task ReadProgramAsync(GameSessionConfig config, CancellationToken cancellationToken)
    {
        // A browser engine loads what it draws with by itself, so what its files name would blame the wrong thing.
        var engine = await Task.Run(
            () => BrowserEngineFinder.Find(config.ProgramFolder, config.Program), cancellationToken);
        if (engine is not null)
        {
            _hasBrowserEngine = true;
            _log.Write(
                LogLevel.Information,
                LogSource,
                $"The game is built on {engine}, which Paneport most likely cannot run yet.");
            return;
        }

        var graphics = await Task.Run(
            () => GraphicsFinder.FindUnsupported(config.ProgramFolder, config.Program, cancellationToken), cancellationToken);
        UnsupportedGraphics = graphics switch
        {
            GraphicsApi.Direct3D8 => "DirectX 8",
            GraphicsApi.Direct3D9 => "DirectX 9",
            GraphicsApi.Direct3D12 => "DirectX 12",
            GraphicsApi.Vulkan => "Vulkan",
            _ => null,
        };
        if (UnsupportedGraphics is { } name)
        {
            _log.Write(LogLevel.Information, LogSource, $"The program names {name}, which Paneport cannot show yet.");
        }
    }

    // Asked at the end, before the stop.
    private void NoteForGuess()
    {
        _endedSoonWithoutSteam = EndedSoonWithoutSteam();
        var wentWrong = FailedOrEndedSoon();
        _mayBeIncomplete = wentWrong && Title is { Source: TitleSource.Local } id && !IsBuiltIn(id);
        _mayBeWrongProgram = wentWrong && _choseProgram;
        var ran = !_startFailed && (!_endedAtStart || _processes.ProgramStarted);
        _endedUnseen = ran && !_sessionFailed && SawNoPicture();
        _engineMayHaveFailed = _hasBrowserEngine && (wentWrong || _endedUnseen);
    }

    private void ForgetGuess()
    {
        UnsupportedGraphics = null;
        _endedUnseen = false;
        _choseProgram = false;
        _mayBeWrongProgram = false;
        _hasBrowserEngine = false;
        _engineMayHaveFailed = false;
        _mayBeIncomplete = false;
        _isWrapped = false;
        _hasOtherPrograms = false;
    }

    // Whether the start failed or the game ended soon, neither by the player nor by the host.
    // A game that ended with 0 after a picture of it was seen was played, however short it was.
    private bool FailedOrEndedSoon()
    {
        if (_playerStopped || QuitEnding is not null || _sessionFailed)
        {
            return false;
        }

        if (_startFailed)
        {
            return true;
        }

        return EndedSoon(ExitCode) && !(ExitCode is 0 && !IsUnseen());
    }

    // Without a count of the presents, as on the Dock path, nobody knows whether there was a picture.
    private bool SawNoPicture() =>
        _dockRun is null && _presentsAtStart is { } start && ReadPresents() is { } now && now <= start;
}
