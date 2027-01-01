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
    /// Gets what may be wrong with an added game whose start failed or that ended soon, or
    /// null: the player did not end it, it did not end with 0 after a picture of it was seen, and no
    /// exact cause is known (session-flow.md section 3). A crash is no such cause. It is a part of
    /// <see cref="Guess"/>, except for a game on a browser engine.
    /// </summary>
    public string? MayBeIncompleteNote
    {
        get
        {
            if (!_mayBeIncomplete || !NoExactCause)
            {
                return null;
            }

            var guess = _isWrapped ? GameEndTexts.CopyProtectionMayHaveStopped
                : _reasons?.Library is { } library ? GameEndTexts.FileMayBeMissing(library)
                : CannotShowNote is not null ? string.Empty
                : GameEndTexts.FilesMayBeIncomplete;
            var note = UiLanguage.Sentences(guess, _hasOtherPrograms ? GameEndTexts.AnotherProgram : string.Empty);
            return note.Length > 0 ? note : null;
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
}
