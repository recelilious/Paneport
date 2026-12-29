// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Logging;

namespace Paneport.Core.Sessions;

// A title's own Windows files go with its removal where the player asks for that. The launch flow
// does it, because it knows whether a session is there and can hold back the title's next start.
public sealed partial class GameSessionController
{
    private readonly Lock _removalLock = new();

    // The titles whose removal takes their Windows files along, under _removalLock.
    private readonly HashSet<TitleId> _removedWithFiles = [];

    /// <summary>Says whether a title is being removed with its own Windows files.</summary>
    /// <param name="id">The title.</param>
    /// <returns>
    /// True from before the files go until the title has gone. The file manager changes nothing in
    /// their drive C meanwhile, and no start of the title begins. Any thread may ask.
    /// </returns>
    public bool IsRemovingWindowsFiles(TitleId id)
    {
        lock (_removalLock)
        {
            return _removedWithFiles.Contains(id);
        }
    }

    // Deletes a title's own Windows files, before the title is removed; the caller disposes what
    // comes back once the title has gone. Null when nothing was deleted: a session is there, or the
    // files could not be set aside.
    internal async Task<IDisposable?> DeleteWindowsFilesAsync(TitleId id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(id);
        lock (_removalLock)
        {
            if (!_removedWithFiles.Add(id))
            {
                return null;
            }
        }

        var removal = new Removal(this, id);
        var deleted = false;
        try
        {
            // Made known above, so that the file manager begins no renaming once this has passed.
            if (_files is not null)
            {
                await _files.PassAsync(cancellationToken);
            }

            // A local title's entry goes with it. A Steam title's stays, so it has to say where its
            // saves were.
            deleted = !IsSessionThere()
                && (id.Source != TitleSource.Steam || await NoteOwnFilesAsync(id, cancellationToken))
                && await _prefixes.DeleteOwnAsync(id, IsSessionThere, cancellationToken);
            return deleted ? removal : null;
        }
        finally
        {
            if (!deleted)
            {
                removal.Dispose();
            }
        }
    }

    // The file manager's rule, which also counts the sessions of the developer mode's pages.
    private bool IsSessionThere() => FileManager.IsSession(Phase, _launchSession.Holder);

    // A title with Windows files of its own ran in them (C-0008 section 5). Where its entry does
    // not say so yet, a later look would find neither the files nor the note, and move the title to
    // the shared ones.
    private async Task<bool> NoteOwnFilesAsync(TitleId id, CancellationToken cancellationToken)
    {
        try
        {
            var title = await _compat.LoadAsync(id, cancellationToken);
            return await NotePrefixAsync(title, PrefixMode.Isolated, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Reading the title's entry failed with {exception.GetType().Name}.");
            return false;
        }
    }

    private sealed class Removal(GameSessionController controller, TitleId id) : IDisposable
    {
        public void Dispose()
        {
            lock (controller._removalLock)
            {
                _ = controller._removedWithFiles.Remove(id);
            }
        }
    }
}
