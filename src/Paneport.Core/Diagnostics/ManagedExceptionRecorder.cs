// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using Paneport.Core.Logging;
using Paneport.Core.Storage;

namespace Paneport.Core.Diagnostics;

/// <summary>
/// Records an unhandled managed exception once, to <c>managed-exception.json</c> in the crash
/// record folder, before the app ends (docs/design/managed-exception-record.md sections 4 and 5).
/// Every entry point calls <see cref="Record"/>, which never throws, never takes a lock and never
/// waits for the UI thread, because it runs where an exception went unhandled, often on a thread
/// that is about to end.
/// </summary>
public sealed class ManagedExceptionRecorder
{
    private const string LogSource = nameof(ManagedExceptionRecorder);

    // How far down an exception's InnerException chain the check for an exception already recorded goes.
    private const int MaxChainDepth = 32;

    private readonly string _folder;
    private readonly IFileSystem _files;
    private readonly ILog _log;
    private readonly BuildStamp _build;
    private readonly TimeProvider _time;
    private readonly Func<Exception, object?>? _keyOf;
    private readonly TimeSpan _gateWaitBound;
    private readonly int _mainThreadId;

    // The managed thread id of the call that writes, or 0; and a count of finished writes, which
    // tells a waiting call that the write it waits for is over.
    private int _owner;
    private int _generation;

    // What the last write recorded. Only the call that holds the gate reads or writes them.
    private Exception? _lastException;
    private object? _lastKey;

    /// <summary>
    /// Creates the recorder. Call it on the main thread: a later call on that thread records
    /// <c>main</c>, one on any other thread <c>other</c>.
    /// </summary>
    /// <param name="folder">The crash record folder.</param>
    /// <param name="files">The file system.</param>
    /// <param name="log">The log. A <see cref="IFlushableLog"/> is flushed after each record.</param>
    /// <param name="build">The build stamp, whose commit and version the record holds.</param>
    /// <param name="time">The clock.</param>
    /// <param name="keyOf">
    /// Gives an exception's key, or null: the iOS head gives the native handle of an
    /// <c>ObjCException</c>'s <c>NSException</c>. It is never trusted not to throw.
    /// </param>
    public ManagedExceptionRecorder(
        string folder, IFileSystem files, ILog log, BuildStamp build, TimeProvider time, Func<Exception, object?>? keyOf = null)
        : this(folder, files, log, build, time, keyOf, GateWaitBound)
    {
    }

    // A shorter bound for the gate's wait, for tests.
    internal ManagedExceptionRecorder(
        string folder, IFileSystem files, ILog log, BuildStamp build, TimeProvider time, Func<Exception, object?>? keyOf, TimeSpan gateWaitBound)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(time);
        _folder = folder;
        _files = files;
        _log = log;
        _build = build;
        _time = time;
        _keyOf = keyOf;
        _gateWaitBound = gateWaitBound;
        _mainThreadId = Environment.CurrentManagedThreadId;
    }

    /// <summary>Gets how long a call waits for another thread's write: 2 seconds, as the host's writer waits.</summary>
    public static TimeSpan GateWaitBound { get; } = TimeSpan.FromSeconds(2);

    /// <summary>Gets how long the log's flush may take after a record: 1 second.</summary>
    public static TimeSpan LogFlushBound { get; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Records an unhandled exception, unless it was recorded already. A call that finds another
    /// thread writing waits until that write is over, at most for <see cref="GateWaitBound"/>, and
    /// writes nothing; a call on the thread that writes returns at once.
    /// </summary>
    /// <param name="exception">The exception, with its inner exceptions.</param>
    /// <param name="entry">The entry point that saw it.</param>
    /// <returns>True when this call wrote the record.</returns>
    public bool Record(Exception exception, ManagedExceptionEntry entry)
    {
        try
        {
            if (exception is null || !TryEnter())
            {
                return false;
            }

            var wrote = false;
            try
            {
                wrote = WriteOnce(exception, entry);
            }
            catch (Exception failure)
            {
                Fail(failure);
            }
            finally
            {
                Exit();
            }

            if (wrote)
            {
                LogRecorded(exception, entry);
            }

            return wrote;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Takes the gate for this thread. A thread that finds another one in it waits for that write
    // and then returns false; one that finds itself in it returns false at once.
    private bool TryEnter()
    {
        var me = Environment.CurrentManagedThreadId;
        var previous = Interlocked.CompareExchange(ref _owner, me, 0);
        if (previous == 0)
        {
            return true;
        }

        if (previous == me)
        {
            return false;
        }

        var generation = Volatile.Read(ref _generation);
        var start = Stopwatch.GetTimestamp();
        while (Volatile.Read(ref _owner) != 0
            && Volatile.Read(ref _generation) == generation
            && Stopwatch.GetElapsedTime(start) < _gateWaitBound)
        {
            Thread.Sleep(1);
        }

        return false;
    }

    private void Exit()
    {
        Interlocked.Increment(ref _generation);
        Volatile.Write(ref _owner, 0);
    }

    private bool WriteOnce(Exception exception, ManagedExceptionEntry entry)
    {
        if (WasRecorded(exception))
        {
            return false;
        }

        var key = KeyOf(exception);
        var record = ManagedExceptionRecordFile.Describe(
            exception, entry, Environment.CurrentManagedThreadId == _mainThreadId, _build, _time.GetUtcNow());
        var bytes = ManagedExceptionRecordFile.Serialize(record);
        var temporary = Path.Combine(_folder, ManagedExceptionRecordFile.TemporaryFileName);
        _files.WriteAllBytes(temporary, bytes);
        _files.ReplaceFile(temporary, Path.Combine(_folder, ManagedExceptionRecordFile.FileName));
        _lastException = exception;
        _lastKey = key;
        return true;
    }

    // True when the exception, or one of its inner exceptions, is the one recorded last or has its key.
    private bool WasRecorded(Exception exception)
    {
        if (_lastException is null)
        {
            return false;
        }

        var current = exception;
        for (var depth = 0; current is not null && depth < MaxChainDepth; depth++)
        {
            if (ReferenceEquals(current, _lastException))
            {
                return true;
            }

            if (_lastKey is not null && _lastKey.Equals(KeyOf(current)))
            {
                return true;
            }

            current = current.InnerException;
        }

        return false;
    }

    // A key function that throws counts as no key.
    private object? KeyOf(Exception exception)
    {
        if (_keyOf is null)
        {
            return null;
        }

        try
        {
            return _keyOf(exception);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void Fail(Exception failure)
    {
        try
        {
            _files.DeleteFile(Path.Combine(_folder, ManagedExceptionRecordFile.TemporaryFileName));
        }
        catch (Exception)
        {
            // The temporary file stays; the next write replaces it.
        }

        try
        {
            _log.Write(LogLevel.Error, LogSource, $"Writing the managed exception record failed with {failure.GetType().Name}.");
        }
        catch (Exception)
        {
            // A log that fails changes nothing for the caller.
        }
    }

    private void LogRecorded(Exception exception, ManagedExceptionEntry entry)
    {
        try
        {
            _log.Write(
                LogLevel.Error,
                LogSource,
                $"An unhandled managed exception was recorded: {ManagedExceptionRecordFile.TypeName(exception.GetType())}, {ManagedExceptionRecordFile.EntryName(entry)}.");
            if (_log is IFlushableLog flushable)
            {
                flushable.Flush(LogFlushBound);
            }
        }
        catch (Exception)
        {
            // The record is on storage; the log line is the lesser part.
        }
    }
}
