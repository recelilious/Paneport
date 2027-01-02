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

    /// <summary>
    /// Gets how many titles are being removed with their own Windows files. It changes on the UI thread, and a page
    /// then asks <see cref="IsRemovingWindowsFiles"/> for its own title.
    /// </summary>
    public int RemovalsWithFiles
    {
        get
        {
            lock (_removalLock)
            {
                return _removedWithFiles.Count;
            }
        }
    }

    // Keeps copies and exports out until the result is disposed, as every removal of a title does. False while
    // one reads the files, and then nothing may go. The result is null where no gate is.
    internal bool TryKeepReadersOut(out IDisposable? alone)
    {
        alone = _files?.TryKeepOut();
        return _files is null || alone is not null;
    }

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

    // Makes the removal of a title with its Windows files known, on the UI thread, where the caller also
    // disposes what it gets once the title has gone or stays. Null while one of the title is under way.
    internal IDisposable? BeginRemovalWithFiles(TitleId id)
    {
        ArgumentNullException.ThrowIfNull(id);
        lock (_removalLock)
        {
            if (!_removedWithFiles.Add(id))
            {
                return null;
            }
        }

        OnPropertyChanged(nameof(RemovalsWithFiles));
        return new Removal(this, id);
    }

    // Deletes the Windows files of a title whose removal has begun, before the title goes. False when
    // nothing was deleted: a session is there, the files are being read, or they could not be set aside.
    internal async Task<bool> DeleteWindowsFilesAsync(TitleId id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (!IsRemovingWindowsFiles(id))
        {
            throw new InvalidOperationException("The title's removal has not begun.");
        }

        // The file manager knows of the removal, so it begins no renaming there once this has passed.
        if (_files is not null)
        {
            await _files.PassAsync(cancellationToken);
        }

        // A copy or an export of the saves that runs is not broken into, and the next one waits.
        using var alone = _files?.TryKeepOut();
        if (IsSessionThere() || (_files is not null && alone is null))
        {
            return false;
        }

        // An added title's entry goes with it, so a note that cannot be written keeps nothing back there.
        return (await NoteOwnFilesAsync(id, cancellationToken) || id.Source == TitleSource.Local)
            && await _prefixes.DeleteOwnAsync(id, IsSessionThere, cancellationToken);
    }

    // The file manager's rule, which also counts the sessions of the developer mode's pages.
    private bool IsSessionThere() => FileManager.IsSession(Phase, _launchSession.Holder);

    // A title with Windows files of its own ran in them (C-0008 section 5). Its entry says so before they
    // go: a Steam title keeps its entry, and one whose removal stops halfway is still there. Without
    // this, a later look would find neither the files nor the note, and move it to the shared ones.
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
                if (!controller._removedWithFiles.Remove(id))
                {
                    return;
                }
            }

            controller.OnPropertyChanged(nameof(RemovalsWithFiles));
        }
    }
}
