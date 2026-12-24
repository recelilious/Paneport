// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading.Channels;

namespace Paneport.Core.Logging;

/// <summary>
/// The log of the device: one file per run, <c>paneport.log</c>, in the logs folder below
/// <c>Library/Caches/Paneport/</c>, which iOS may purge (C-0004 section 4). The files of three
/// earlier runs are kept (<see cref="FileNames"/>), the newest as <c>paneport.previous.log</c>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Write"/> returns at once from any thread: a line goes into a queue, and one
/// background task appends it to the file, flushing whenever the queue runs empty. Each line is
/// <c>time level source: message</c>, with the time in UTC.
/// </para>
/// <para>
/// A run's file stops growing at <see cref="MaxBytes"/>, with one last line that says so. The log
/// holds no password, token or other secret (C-0010 section 2); the export of a session takes the
/// end of each file, scrubbed as C-0004 section 4 asks (<see cref="Sessions.ExportContext"/>).
/// </para>
/// <para>
/// When a write or a flush fails, such as on a full device, the log stops for the rest of the run:
/// the queue is closed and emptied, so later lines are dropped at once instead of piling up in
/// memory.
/// </para>
/// </remarks>
public sealed class FileLog : IFlushableLog, IDisposable
{
    /// <summary>The name of the current run's file.</summary>
    public const string FileName = "paneport.log";

    /// <summary>The name of the newest earlier run's file.</summary>
    public const string PreviousFileName = "paneport.previous.log";

    /// <summary>The size at which a run's file stops growing.</summary>
    public const long MaxBytes = 4 * 1024 * 1024;

    /// <summary>
    /// Gets the names of the log's files, this run's first and then the three earlier runs', the newest
    /// first.
    /// </summary>
    public static IReadOnlyList<string> FileNames { get; } =
        [FileName, PreviousFileName, "paneport.previous.2.log", "paneport.previous.3.log"];

    private const string LimitLine = "The log reached its size limit; later lines are dropped.";

    private readonly Channel<string> _lines = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
    private readonly TimeProvider _time;
    private readonly Task _writer;

    // Lines queued, and lines the writer has taken from the queue and flushed. A flush waits for
    // the second to reach the first as it was when the flush was called. A line is counted before
    // it is queued, so that the count a flush reads covers the caller's own line and every line
    // ahead of it in the queue, whichever threads wrote them.
    private long _queued;
    private long _flushed;

    /// <summary>Starts the log in a folder, which it creates if needed, and keeps the files of three earlier runs.</summary>
    /// <param name="folder">The logs folder.</param>
    /// <param name="time">The clock that stamps the lines.</param>
    /// <exception cref="IOException">The folder or the file cannot be opened. The message can hold a local path.</exception>
    public FileLog(string folder, TimeProvider time)
        : this(folder, time, path => new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
    {
    }

    // Opens the run's file through openFile, which a test replaces to make the writes fail.
    internal FileLog(string folder, TimeProvider time, Func<string, Stream> openFile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(openFile);
        _time = time;
        Directory.CreateDirectory(folder);
        Path = System.IO.Path.Combine(folder, FileName);
        var failure = KeepEarlierRuns(folder);
        var stream = openFile(Path);
        _writer = Task.Run(() => WriteLinesAsync(stream));
        if (failure is not null)
        {
            Write(LogLevel.Warning, nameof(FileLog), $"Keeping an earlier run's log failed with {failure}.");
        }
    }

    /// <summary>Gets the path of the current run's file.</summary>
    public string Path { get; }

    // Completes when the queue is closed and empty: after Dispose, or once a write failed.
    internal Task Closed => _lines.Reader.Completion;

    /// <inheritdoc />
    public void Write(LogLevel level, string source, string message)
    {
        var time = _time.GetUtcNow().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        Interlocked.Increment(ref _queued);
        if (!_lines.Writer.TryWrite($"{time} {level} {source}: {message}"))
        {
            Interlocked.Decrement(ref _queued);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// It polls instead of waiting on a lock, because the managed exception recorder calls it where
    /// an exception went unhandled, and the code that threw may hold a lock
    /// (docs/design/managed-exception-record.md section 3).
    /// </remarks>
    public bool Flush(TimeSpan bound)
    {
        try
        {
            var target = Interlocked.Read(ref _queued);
            var start = Stopwatch.GetTimestamp();
            while (!_lines.Reader.Completion.IsCompleted)
            {
                if (Interlocked.Read(ref _flushed) >= target)
                {
                    return true;
                }

                if (Stopwatch.GetElapsedTime(start) >= bound)
                {
                    return false;
                }

                Thread.Sleep(1);
            }

            return false;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Writes the lines in the queue, and closes the file.</summary>
    public void Dispose()
    {
        _lines.Writer.TryComplete();
        _writer.Wait(TimeSpan.FromSeconds(5));
    }

    // Moves each run's file one place on, the oldest first. A move that fails must not keep the app from
    // opening its log: it gives the failure's type, and the others are still tried.
    private static string? KeepEarlierRuns(string folder)
    {
        string? failure = null;
        for (var index = FileNames.Count - 1; index > 0; index--)
        {
            try
            {
                var from = System.IO.Path.Combine(folder, FileNames[index - 1]);
                if (File.Exists(from))
                {
                    File.Move(from, System.IO.Path.Combine(folder, FileNames[index]), overwrite: true);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                failure = exception.GetType().Name;
            }
        }

        return failure;
    }

    // Writes until the queue is closed. A failed write or flush stops the log: the queue is
    // closed, so that Write drops later lines, and what it still holds is dropped too.
    private async Task WriteLinesAsync(Stream stream)
    {
        try
        {
            await WriteUntilClosedAsync(stream).ConfigureAwait(false);
        }
        catch (Exception)
        {
            _lines.Writer.TryComplete();
            while (_lines.Reader.TryRead(out _))
            {
            }
        }
    }

    private async Task WriteUntilClosedAsync(Stream stream)
    {
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var writer = new StreamWriter(stream, encoding) { NewLine = "\n" };
        await using var writerScope = writer.ConfigureAwait(false);
        long written = 0;
        var limitReached = false;
        long taken = 0;

        // Each wake-up writes every line that is queued, then flushes once.
        while (await _lines.Reader.WaitToReadAsync().ConfigureAwait(false))
        {
            while (_lines.Reader.TryRead(out var line))
            {
                taken++;
                if (limitReached)
                {
                    continue;
                }

                var size = encoding.GetByteCount(line) + 1;
                if (written + size > MaxBytes)
                {
                    limitReached = true;
                    await writer.WriteLineAsync(LimitLine).ConfigureAwait(false);
                }
                else
                {
                    written += size;
                    await writer.WriteLineAsync(line).ConfigureAwait(false);
                }
            }

            await writer.FlushAsync().ConfigureAwait(false);
            Interlocked.Exchange(ref _flushed, taken);
        }
    }
}
