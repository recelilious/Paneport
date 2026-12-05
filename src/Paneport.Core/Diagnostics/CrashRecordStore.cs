// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using Paneport.Core.Logging;
using Paneport.Core.Storage;

namespace Paneport.Core.Diagnostics;

/// <summary>
/// The crash records of the previous run: <c>crash-record.bin</c> of the native host
/// (C-0005 section 2) and <c>managed-exception.json</c> of the managed exception recorder
/// (docs/design/managed-exception-record.md), both in the crash record folder, which the app reads
/// at launch. The records show on Diagnostics until the user dismisses them, and are then deleted.
/// A malformed record is reported the same way and never stops the app.
/// </summary>
/// <remarks>
/// A record that this run writes, such as the developer menu's test record, replaces the file but
/// not <see cref="Current"/> or <see cref="ManagedException"/>, which stay the launch's reading.
/// Dismissing deletes each file only while it still holds the bytes read at launch, so a newer
/// record waits for the next launch.
/// </remarks>
public sealed class CrashRecordStore
{
    /// <summary>The crash record's file name, which <c>pp_init</c> composes in its folder.</summary>
    public const string FileName = "crash-record.bin";

    /// <summary>The file that keeps which records the user was told of: the SHA-256 of their bytes.</summary>
    public const string NoticedFileName = "crash-record.noticed";

    private const string LogSource = nameof(CrashRecordStore);

    private readonly IFileSystem _files;
    private readonly ILog _log;
    private readonly string _path;
    private readonly string _managedPath;
    private readonly string _noticedPath;
    private byte[]? _launchBytes;
    private byte[]? _managedLaunchBytes;

    /// <summary>Creates the store for a crash record folder.</summary>
    /// <param name="folder">The crash record folder, which <c>pp_init</c> receives too.</param>
    /// <param name="files">The file system.</param>
    /// <param name="log">The log.</param>
    public CrashRecordStore(string folder, IFileSystem files, ILog log)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(log);
        _files = files;
        _log = log;
        _path = Path.Combine(folder, FileName);
        _managedPath = Path.Combine(folder, ManagedExceptionRecordFile.FileName);
        _noticedPath = Path.Combine(folder, NoticedFileName);
    }

    /// <summary>Gets what the launch found of the host's record, or <see cref="CrashRecordReading.None"/> once dismissed.</summary>
    public CrashRecordReading Current { get; private set; } = CrashRecordReading.None;

    /// <summary>Gets what the launch found of the managed exception record, or <see cref="ManagedExceptionReading.None"/> once dismissed.</summary>
    public ManagedExceptionReading ManagedException { get; private set; } = ManagedExceptionReading.None;

    /// <summary>Gets whether both records are valid and belong to the same end of a run.</summary>
    public bool RecordsPair =>
        ManagedException.Record is { } managed && Current.Record is { } host && CrashRecordPairing.Pairs(managed, host);

    /// <summary>
    /// Gets whether the app still owes the user the word that a previous launch left a crash record,
    /// of either kind: there is one that no launch has shown yet.
    /// </summary>
    public bool NoticeDue { get; private set; }

    /// <summary>Reads the previous run's records. The app calls it once, at launch.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>What the host's file holds; <see cref="ManagedException"/> holds the other.</returns>
    public async Task<CrashRecordReading> ReadAtLaunchAsync(CancellationToken cancellationToken)
    {
        await ReadHostRecordAsync(cancellationToken).ConfigureAwait(false);
        await ReadManagedRecordAsync(cancellationToken).ConfigureAwait(false);
        NoticeDue = (_launchBytes is not null || _managedLaunchBytes is not null)
            && !await WasNoticedAsync(cancellationToken).ConfigureAwait(false);
        return Current;
    }

    /// <summary>
    /// Notes that the user was told of the records, so that no later launch says it again. The records
    /// themselves stay on Diagnostics until they are dismissed.
    /// </summary>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes once it is noted.</returns>
    public async Task MarkNoticedAsync(CancellationToken cancellationToken)
    {
        if (!NoticeDue)
        {
            return;
        }

        NoticeDue = false;
        try
        {
            await _files.WriteAllBytesAsync(_noticedPath, LaunchHash(), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Noting the crash notice failed with {exception.GetType().Name}.");
        }
    }

    /// <summary>
    /// Dismisses both records: deletes each file while it still holds what the launch read, and
    /// shows no record from then on.
    /// </summary>
    /// <param name="cancellationToken">Cancels the check of the files.</param>
    /// <returns>A task that completes when the records are dismissed.</returns>
    public async Task DismissAsync(CancellationToken cancellationToken)
    {
        if (Current.Status != CrashRecordStatus.None)
        {
            await DeleteWhileUnchangedAsync(_path, _launchBytes, "crash record", cancellationToken).ConfigureAwait(false);
            _launchBytes = null;
            Current = CrashRecordReading.None;
        }

        if (ManagedException.Status != CrashRecordStatus.None)
        {
            await DeleteWhileUnchangedAsync(_managedPath, _managedLaunchBytes, "managed exception record", cancellationToken).ConfigureAwait(false);
            _managedLaunchBytes = null;
            ManagedException = ManagedExceptionReading.None;
        }

        NoticeDue = false;
    }

    // The mark is over both files, so a new record of either kind is announced again.
    private byte[] LaunchHash() => SHA256.HashData([.. _launchBytes ?? [], .. _managedLaunchBytes ?? []]);

    private async Task<bool> WasNoticedAsync(CancellationToken cancellationToken)
    {
        try
        {
            return _files.FileExists(_noticedPath)
                && (await _files.ReadAllBytesAsync(_noticedPath, cancellationToken).ConfigureAwait(false))
                    .AsSpan().SequenceEqual(LaunchHash());
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Reading the crash notice's mark failed with {exception.GetType().Name}.");
            return false;
        }
    }

    private async Task ReadHostRecordAsync(CancellationToken cancellationToken)
    {
        if (!_files.FileExists(_path))
        {
            Current = CrashRecordReading.None;
            return;
        }

        try
        {
            _launchBytes = await _files.ReadAllBytesAsync(_path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Reading the crash record failed with {exception.GetType().Name}.");
            Current = CrashRecordReading.Malformed("The crash record file could not be read.");
            return;
        }

        Current = CrashRecordReader.Parse(_launchBytes);
        if (Current.Status == CrashRecordStatus.Malformed)
        {
            _log.Write(LogLevel.Warning, LogSource, $"The crash record is malformed: {Current.Problem}");
        }
        else if (Current.Record is { } record)
        {
            _log.Write(LogLevel.Warning, LogSource, $"The previous run left a crash record: {record.SignalName}, {record.ThreadRoleName}{(record.IsTest ? ", a test record" : string.Empty)}.");
        }
    }

    private async Task ReadManagedRecordAsync(CancellationToken cancellationToken)
    {
        if (!_files.FileExists(_managedPath))
        {
            ManagedException = ManagedExceptionReading.None;
            return;
        }

        try
        {
            _managedLaunchBytes = await _files.ReadAllBytesAsync(_managedPath, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Reading the managed exception record failed with {exception.GetType().Name}.");
            ManagedException = ManagedExceptionReading.Malformed("The managed exception record file could not be read.");
            return;
        }

        ManagedException = ManagedExceptionRecordFile.Parse(_managedLaunchBytes);
        if (ManagedException.Status == CrashRecordStatus.Malformed)
        {
            _log.Write(LogLevel.Warning, LogSource, $"The managed exception record is malformed: {ManagedException.Problem}");
        }
        else if (ManagedException.Record is { } record)
        {
            _log.Write(LogLevel.Warning, LogSource, $"The previous run left a managed exception record: {record.Exceptions[0].Type}.");
        }
    }

    private async Task DeleteWhileUnchangedAsync(string path, byte[]? launchBytes, string what, CancellationToken cancellationToken)
    {
        try
        {
            if (launchBytes is null)
            {
                // The launch could not read the file, so nothing tells a newer record apart;
                // without the deletion an unreadable file would show at every launch.
                _files.DeleteFile(path);
            }
            else if (_files.FileExists(path))
            {
                var bytes = await _files.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
                if (bytes.AsSpan().SequenceEqual(launchBytes))
                {
                    _files.DeleteFile(path);
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Deleting the {what} failed with {exception.GetType().Name}.");
        }
    }
}
