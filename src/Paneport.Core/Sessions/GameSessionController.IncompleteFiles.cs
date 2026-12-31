// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Texts;

namespace Paneport.Core.Sessions;

public sealed partial class GameSessionController
{
    // Whether an added game's start failed or the game ended soon.
    private bool _mayBeIncomplete;

    // What the title said at its launch: whether its program is a wrapper, and whether its folder
    // holds other programs.
    private bool _isWrapped;
    private bool _hasOtherPrograms;

    /// <summary>
    /// Gets what may be wrong with an added game whose start failed or that ended within a minute, or
    /// null: the player did not end it, it did not end with 0 after a picture of it was seen, and no
    /// exact cause is known (session-flow.md section 3). A crash is no such cause. A library that a
    /// later line names changes the note, with a change of this property; a cause that becomes known
    /// after the end takes it away, with a change of <see cref="Notice"/>.
    /// </summary>
    public string? MayBeIncompleteNote
    {
        get
        {
            if (!_mayBeIncomplete || Cause is not (null or { Cause: EndCause.Crash }))
            {
                return null;
            }

            var guess = _isWrapped ? GameEndTexts.CopyProtectionMayHaveStopped
                : _reasons?.Library is { } library ? GameEndTexts.FileMayBeMissing(library)
                : GameEndTexts.FilesMayBeIncomplete;
            return UiLanguage.Sentences(guess, _hasOtherPrograms ? GameEndTexts.AnotherProgram : string.Empty);
        }
    }

    // Read before the start, since nothing can be read any more once the game has ended.
    private async Task ReadForTheEndAsync(TitleId id, bool isWrapped, CancellationToken cancellationToken)
    {
        _isWrapped = isWrapped;
        try
        {
            _hasOtherPrograms = (await _importer.ProgramsOfAsync(id, cancellationToken)).Count > 1;
        }
        catch (ImportException)
        {
            // The note then says nothing of another program.
        }
    }

    // Asked at the end. A game that ended with 0 after a picture of it was seen was played, however
    // short it was.
    private bool AddedGameFailedOrEndedSoon()
    {
        if (_playerStopped || QuitEnding is not null || _sessionFailed
            || Title is not { Source: TitleSource.Local } id || IsBuiltIn(id))
        {
            return false;
        }

        if (_startFailed)
        {
            return true;
        }

        var endedSoon = _runningSince is { } since
            ? _time.GetElapsedTime(since) < s_surelyRan
            : ExitCode is not null;
        return endedSoon && !(ExitCode is 0 && !IsUnseen());
    }
}
