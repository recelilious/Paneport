// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;

namespace Paneport.Core.Gates;

/// <summary>
/// The file that keeps the last run of the signal gate: <c>signal-gate.txt</c> in
/// <c>Library/Caches/Paneport/</c> (C-0004 section 4), which iOS may purge while the app does not run.
/// </summary>
/// <remarks>
/// A failed read or write is logged with its exception type only, because a message can hold a
/// local path, and is never thrown.
/// </remarks>
public sealed class SignalGateRecordStore
{
    /// <summary>The record's file name.</summary>
    public const string FileName = "signal-gate.txt";

    private const string LogSource = nameof(SignalGateRecordStore);

    private readonly IFileSystem _files;
    private readonly ILog _log;
    private readonly PersonalDataRedactor _redactor;
    private readonly string _folder;
    private readonly string _path;
    private readonly Lock _lock = new();
    private Task _lastWrite = Task.CompletedTask;

    /// <summary>Creates the store for a folder.</summary>
    /// <param name="folder">The full path of <c>Library/Caches/Paneport/</c>.</param>
    /// <param name="files">The file system.</param>
    /// <param name="log">The log.</param>
    /// <param name="redactor">Removes the personal data of what is written and of what is read.</param>
    public SignalGateRecordStore(string folder, IFileSystem files, ILog log, PersonalDataRedactor redactor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(redactor);
        _files = files;
        _log = log;
        _redactor = redactor;
        _folder = folder;
        _path = Path.Combine(folder, FileName);
    }

    /// <summary>
    /// Writes a record in place of the last one, in one step. It returns at once: the text is made and
    /// written on a thread of the thread pool, after the writes asked for before it.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <returns>A task that completes when the write ended, also when it failed. It never faults.</returns>
    public Task SaveAsync(SignalGateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        lock (_lock)
        {
            var before = _lastWrite;
            _lastWrite = Task.Run(() => WriteAsync(before, record));
            return _lastWrite;
        }
    }

    /// <summary>Reads the record that an earlier launch left.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>What the page shows of it.</returns>
    public async Task<SignalGateRecordReading> ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (!_files.FileExists(_path))
            {
                return SignalGateRecordReading.None;
            }

            var bytes = await _files.ReadAllBytesAsync(_path, cancellationToken).ConfigureAwait(false);
            return SignalGateRecordReading.Parse(bytes, _redactor);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Reading the signal gate record failed with {exception.GetType().Name}.");
            return SignalGateRecordReading.Damaged;
        }
    }

    /// <summary>Deletes the record, for the simulator walk, which plants one.</summary>
    public void Delete() => _files.DeleteFile(_path);

    private async Task WriteAsync(Task before, SignalGateRecord record)
    {
        await before.ConfigureAwait(false);
        try
        {
            var temporary = _path + ".tmp";
            _files.CreateDirectory(_folder);
            await _files.WriteAllBytesAsync(temporary, Encoding.UTF8.GetBytes(record.ToText(_redactor)), CancellationToken.None).ConfigureAwait(false);
            _files.ReplaceFile(temporary, _path);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Writing the signal gate record failed with {exception.GetType().Name}.");
        }
    }
}
