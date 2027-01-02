// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Diagnostics;
using Paneport.Core.Dock;
using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Receiving;
using Paneport.Core.Steam;
using Paneport.Core.ViewModels;

namespace Paneport.Core;

/// <summary>
/// Starts the app's run once per process: the first sample of the memory timeline, the timer that
/// samples it from then on, the place of the check program in the library, the first load of the pages, the sweep of
/// what an interrupted import left, the recovery of what an ended run of the file manager or a transfer from a
/// computer left, and the notes of played titles' Windows files
/// (docs/design/ios-app-head.md section 3).
/// </summary>
/// <remarks>
/// A head calls <see cref="TryStart"/> on the UI thread once its view is on screen. A later
/// call does nothing: iOS may disconnect a scene and connect it again in the same process, which
/// gives it a new root view controller, and the timeline must keep one sample a second and the
/// pages their place. The timer runs for the rest of the process.
/// </remarks>
public sealed class AppStart
{
    private readonly MemoryMonitor _memory;
    private readonly Func<Func<bool>, TimeSpan, IDisposable> _runTimer;
    private readonly IValveClientCacheCleaner _valveCache;
    private readonly IDockLibraryDrive? _dockDrive;
    private readonly GameImporter? _importer;
    private readonly Action? _firstLoad;
    private readonly PlayedPrefixNotes? _prefixNotes;
    private readonly FileManager? _files;
    private readonly FileReceiver? _receiver;
    private readonly ILog? _log;
    private IDisposable? _timer;

    /// <summary>Prepares the start of a run.</summary>
    /// <param name="memory">The memory timeline.</param>
    /// <param name="runTimer">
    /// Starts a timer on the UI thread that calls a function at an interval for as long as it returns
    /// true, as Avalonia's <c>DispatcherTimer.Run</c> does, and returns what stops the timer.
    /// </param>
    /// <param name="valveCache">
    /// Deletes the login state that Valve's client may have cached in a prefix. It runs first in
    /// <see cref="TryStart"/>, before the pages load and so before any session can start; null where the
    /// head has no prefixes.
    /// </param>
    /// <param name="log">The log of a failed cleanup, or null.</param>
    /// <param name="dockDrive">
    /// Removes the library drive that a Dock session of a killed run may have left, right after the
    /// cleanup; null where the head has no prefixes.
    /// </param>
    /// <param name="importer">
    /// Deletes what an import left when the app ended in the middle of it, and gives the check program its place in the
    /// library; null where the head has no games.
    /// </param>
    /// <param name="firstLoad">
    /// Loads the first page, such as <see cref="ShellViewModel.StartCommand"/>; null where the pages load
    /// by themselves once they show, which must then be after <see cref="TryStart"/>.
    /// </param>
    /// <param name="prefixNotes">
    /// Notes the Windows files of titles that were played before a start noted them; null where the head has
    /// no games.
    /// </param>
    /// <param name="files">
    /// Puts right what a work on files left when the app ended in the middle of it; null where the head has no
    /// file manager.
    /// </param>
    /// <param name="receiver">
    /// Brings a transfer from a computer to its end that was whole when the app ended; null where the head receives
    /// nothing.
    /// </param>
    public AppStart(
        MemoryMonitor memory,
        Func<Func<bool>, TimeSpan, IDisposable> runTimer,
        IValveClientCacheCleaner? valveCache = null,
        ILog? log = null,
        IDockLibraryDrive? dockDrive = null,
        GameImporter? importer = null,
        Action? firstLoad = null,
        PlayedPrefixNotes? prefixNotes = null,
        FileManager? files = null,
        FileReceiver? receiver = null)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(runTimer);
        _memory = memory;
        _runTimer = runTimer;
        _valveCache = valveCache ?? new NoValveClientCacheCleaner();
        _log = log;
        _dockDrive = dockDrive;
        _importer = importer;
        _firstLoad = firstLoad;
        _prefixNotes = prefixNotes;
        _files = files;
        _receiver = receiver;
    }

    /// <summary>Gets a value indicating whether the run has started.</summary>
    public bool Started => _timer is not null;

    /// <summary>Starts the run, unless it has started already. UI thread only.</summary>
    /// <returns>True when this call started the run.</returns>
    public bool TryStart()
    {
        if (_timer is not null)
        {
            return false;
        }

        CleanValveCache();
        _dockDrive?.RemoveAll();

        // On a worker thread; whatever uses the files waits for it.
        _ = _files?.RecoverAsync();
        _ = _receiver?.RecoverAsync();
        _memory.Sample();
        _timer = _runTimer(SampleMemory, MemoryMonitor.Interval);

        // On a worker thread, before all other work of the importer, because the first list of the library waits for it.
        _ = _importer?.PlaceGameCheckAsync();
        _firstLoad?.Invoke();
        _ = SweepImportsAsync();

        // On a worker thread too; a page that needs the notes waits for them.
        _ = _prefixNotes?.NoteAsync();
        return true;
    }

    // The leftover can hold a whole game, so it goes on a worker thread, and nothing waits for it but
    // the importer's next operation. A look of the import page sweeps again.
    private async Task SweepImportsAsync()
    {
        if (_importer is null)
        {
            return;
        }

        try
        {
            await _importer.SweepAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _log?.Write(LogLevel.Warning, nameof(AppStart), $"Sweeping the leftovers of an import failed with {exception.GetType().Name}.");
        }
    }

    // C-0007 section 3: Valve's cached login state goes at every launch, before any session can start. A
    // failure never stops the launch; the cleaner counts what it cannot delete and does not throw.
    private void CleanValveCache()
    {
        try
        {
            _ = _valveCache.CleanAllPrefixes();
        }
        catch (Exception exception)
        {
            _log?.Write(LogLevel.Warning, nameof(AppStart), $"Cleaning Valve's cached login state at launch failed with {exception.GetType().Name}.");
        }
    }

    private bool SampleMemory()
    {
        _memory.Sample();
        return true;
    }
}
