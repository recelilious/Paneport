// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using Paneport.Core.Logging;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Logging;

// The log file of the device, in a temporary folder: lines from many threads arrive whole, each
// with its UTC time, level and source, and the previous run's file is kept once.
public sealed class FileLogTests
{
    [Fact]
    public void LinesFromManyThreadsArriveWholeWithTheirTimeLevelAndSource()
    {
        using var folder = new TemporaryFolder();
        var time = new FakeTimeProvider();
        string path;
        using (var log = new FileLog(folder.Path, time))
        {
            path = log.Path;
            var writers = Enumerable.Range(0, 8).Select(thread => new Thread(() =>
            {
                for (var line = 0; line < 100; line++)
                {
                    log.Write(LogLevel.Information, $"Thread{thread}", $"line {line}");
                }
            })).ToList();
            writers.ForEach(writer => writer.Start());
            writers.ForEach(writer => writer.Join());
        }

        var lines = File.ReadAllLines(path);
        Assert.Equal(800, lines.Length);
        Assert.All(lines, line => Assert.Matches(@"^2026-11-15T12:00:00\.000Z Information Thread\d: line \d+$", line));
        for (var thread = 0; thread < 8; thread++)
        {
            var mine = lines.Where(line => line.Contains($" Thread{thread}: ", StringComparison.Ordinal)).ToList();
            Assert.Equal(Enumerable.Range(0, 100).Select(line => $"line {line}"), mine.Select(line => line[(line.LastIndexOf(':') + 2)..]));
        }
    }

    [Fact]
    public void ThePreviousRunsFileIsKeptOnce()
    {
        using var folder = new TemporaryFolder();
        var time = new FakeTimeProvider();
        using (var first = new FileLog(folder.Path, time))
        {
            first.Write(LogLevel.Warning, "Run", "first");
        }

        using (var second = new FileLog(folder.Path, time))
        {
            second.Write(LogLevel.Error, "Run", "second");
        }

        using (var third = new FileLog(folder.Path, time))
        {
            third.Write(LogLevel.Debug, "Run", "third");
        }

        Assert.Equal(["2026-11-15T12:00:00.000Z Debug Run: third"], File.ReadAllLines(Path.Combine(folder.Path, FileLog.FileName)));
        Assert.Equal(["2026-11-15T12:00:00.000Z Error Run: second"], File.ReadAllLines(Path.Combine(folder.Path, FileLog.PreviousFileName)));
    }

    [Fact]
    public void FiveRunsLeaveThisRunsFileAndThreeEarlierOnes()
    {
        using var folder = new TemporaryFolder();
        for (var run = 1; run <= 5; run++)
        {
            using var log = new FileLog(folder.Path, new FakeTimeProvider());
            log.Write(LogLevel.Information, "Run", $"run {run}");
        }

        Assert.Equal(
            ["paneport.log", "paneport.previous.2.log", "paneport.previous.3.log", "paneport.previous.log"],
            Directory.GetFiles(folder.Path).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(
            ["run 5", "run 4", "run 3", "run 2"],
            FileLog.FileNames.Select(name => Assert.Single(File.ReadAllLines(Path.Combine(folder.Path, name))).Split(": ")[1]));
    }

    // A folder in the place of an earlier run's file makes its move fail.
    [Fact]
    public void AMoveThatFailsDoesNotKeepTheLogFromOpening()
    {
        using var folder = new TemporaryFolder();
        Directory.CreateDirectory(Path.Combine(folder.Path, FileLog.FileNames[2]));
        File.WriteAllText(Path.Combine(folder.Path, FileLog.PreviousFileName), "earlier\n");
        File.WriteAllText(Path.Combine(folder.Path, FileLog.FileName), "last\n");

        using (var log = new FileLog(folder.Path, new FakeTimeProvider()))
        {
            log.Write(LogLevel.Information, "Run", "this run");
        }

        Assert.Equal(["last"], File.ReadAllLines(Path.Combine(folder.Path, FileLog.PreviousFileName)));
        var lines = File.ReadAllLines(Path.Combine(folder.Path, FileLog.FileName));
        Assert.Contains("FileLog: Keeping an earlier run's log failed with ", lines[0], StringComparison.Ordinal);
        Assert.EndsWith("Run: this run", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void ARunsFileStopsAtItsLimitWithOneLastLine()
    {
        using var folder = new TemporaryFolder();
        var line = new string('x', 1024);
        string path;
        using (var log = new FileLog(folder.Path, new FakeTimeProvider()))
        {
            path = log.Path;
            for (var count = 0; count < (FileLog.MaxBytes / 1024) + 50; count++)
            {
                log.Write(LogLevel.Information, "Big", line);
            }
        }

        Assert.True(new FileInfo(path).Length <= FileLog.MaxBytes + 256);
        Assert.Equal("The log reached its size limit; later lines are dropped.", File.ReadLines(path).Last());
    }

    [Fact]
    public async Task AFailedWriteStopsTheLogAndDropsLaterLines()
    {
        // A full device, as a stream whose writes fail: the log closes its queue rather than
        // keeping every later line in memory, and neither Write nor Dispose throws.
        using var folder = new TemporaryFolder();
        var stream = new FailingStream();
        var log = new FileLog(folder.Path, new FakeTimeProvider(), _ => stream);

        log.Write(LogLevel.Information, "Run", "the line whose flush fails");
        await log.Closed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.True(stream.WriteAttempted);
        for (var line = 0; line < 1000; line++)
        {
            log.Write(LogLevel.Information, "Run", "a line that is dropped");
        }

        Assert.True(log.Closed.IsCompletedSuccessfully);
        log.Dispose();
    }

    [Fact]
    public async Task LinesQueuedDuringAFailingWriteAreDroppedWithTheQueue()
    {
        // A busy run on a slow, full device: lines keep arriving while the failing write is still
        // in progress. The log empties the queue when the write fails, so Closed completes and no
        // line stays in memory. The lines are written only once the write has started, because the
        // writer would read earlier ones in the batch that fails.
        using var folder = new TemporaryFolder();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stream = new FailingStream(release.Task);
        var log = new FileLog(folder.Path, new FakeTimeProvider(), _ => stream);

        log.Write(LogLevel.Information, "Run", "the line whose flush fails");
        await stream.Entered.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        for (var line = 0; line < 500; line++)
        {
            log.Write(LogLevel.Information, "Run", "a line queued while the write fails");
        }

        release.SetResult();
        await log.Closed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        log.Dispose();
    }

    [Fact]
    public void TheBoundedFlushWritesTheQueuedLinesBeforeItReturns()
    {
        using var folder = new TemporaryFolder();
        using var log = new FileLog(folder.Path, new FakeTimeProvider());
        for (var line = 0; line < 200; line++)
        {
            log.Write(LogLevel.Information, "Run", $"line {line}");
        }

        Assert.True(log.Flush(TimeSpan.FromSeconds(30)));

        // The file is read while the log still has it open, so the lines are on it already.
        Assert.Equal(200, ReadWhileOpen(log.Path).Length);
        Assert.True(log.Flush(TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void TheBoundedFlushCoversTheCallersOwnLineWhileOtherThreadsWrite()
    {
        using var folder = new TemporaryFolder();
        using var log = new FileLog(folder.Path, new FakeTimeProvider());
        var missed = new ConcurrentBag<string>();
        var writers = Enumerable.Range(0, 8).Select(thread => new Thread(() =>
        {
            for (var line = 0; line < 25; line++)
            {
                var mine = $" Thread{thread}: line {line}";
                log.Write(LogLevel.Information, $"Thread{thread}", $"line {line}");
                if (!log.Flush(TimeSpan.FromSeconds(30))
                    || !ReadWhileOpen(log.Path).Any(written => written.EndsWith(mine, StringComparison.Ordinal)))
                {
                    missed.Add(mine);
                }
            }
        })).ToList();
        writers.ForEach(writer => writer.Start());
        writers.ForEach(writer => writer.Join());

        Assert.Empty(missed);
    }

    [Fact]
    public void TheBoundedFlushReturnsFalseWithinItsBoundWhenTheWriterIsStuck()
    {
        using var folder = new TemporaryFolder();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var log = new FileLog(folder.Path, new FakeTimeProvider(), _ => new FailingStream(release.Task));
        log.Write(LogLevel.Information, "Run", "a line that the stuck writer holds");

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var flushed = log.Flush(TimeSpan.FromMilliseconds(200));
        watch.Stop();

        Assert.False(flushed);
        Assert.InRange(watch.Elapsed, TimeSpan.FromMilliseconds(150), TimeSpan.FromSeconds(10));
        release.SetResult();
        log.Dispose();
    }

    [Fact]
    public void TheBoundedFlushReturnsFalseAtOnceWhenTheLogStopped()
    {
        using var folder = new TemporaryFolder();
        var log = new FileLog(folder.Path, new FakeTimeProvider());
        log.Write(LogLevel.Information, "Run", "a line");
        log.Dispose();

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var flushed = log.Flush(TimeSpan.FromSeconds(30));

        Assert.False(flushed);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5));
    }

    private static string[] ReadWhileOpen(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    // A stream that accepts nothing, as a file on a full device does. With a release, a write
    // waits for it before it fails, as on a slow device.
    private sealed class FailingStream(Task? release = null) : Stream
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool WriteAttempted { get; private set; }

        // Completes when the first write starts.
        public Task Entered => _entered.Task;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            WriteAttempted = true;
            _entered.TrySetResult();
            throw new IOException("No space left on device.");
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            WriteAttempted = true;
            _entered.TrySetResult();
            if (release is not null)
            {
                await release.ConfigureAwait(false);
            }

            throw new IOException("No space left on device.");
        }
    }
}
