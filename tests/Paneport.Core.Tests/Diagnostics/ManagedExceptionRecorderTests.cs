// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using Paneport.Core.Diagnostics;
using Paneport.Core.Logging;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Diagnostics;

// S2.4.1: an unhandled exception is recorded once, however many entry points see it; the write
// is on storage before Record returns; and nothing ever escapes Record.
public sealed class ManagedExceptionRecorderTests
{
    private const string Folder = "/container/Library/Caches/Paneport";
    private const string RecordPath = Folder + "/managed-exception.json";
    private const string TemporaryPath = Folder + "/managed-exception.tmp";

    private static readonly BuildStamp s_build = new("53c36ae", "0.1.0 (12)", "Debug", "CoreCLR", "JIT", "off", "static");

    [Fact]
    public void TheBoundsAreTwoSecondsForTheGateAndOneForTheLog()
    {
        Assert.Equal(TimeSpan.FromSeconds(2), ManagedExceptionRecorder.GateWaitBound);
        Assert.Equal(TimeSpan.FromSeconds(1), ManagedExceptionRecorder.LogFlushBound);
    }

    [Fact]
    public void AnExceptionIsWrittenToATemporaryFileAndRenamedOverTheRecord()
    {
        var files = new FakeFileSystem();
        var time = new FakeTimeProvider();
        var recorder = new ManagedExceptionRecorder(Folder, files, new RecordingLog(), s_build, time);

        Assert.True(recorder.Record(Thrown(new InvalidOperationException("message")), ManagedExceptionEntry.Dispatcher));

        Assert.Equal([$"start {TemporaryPath}", $"end {TemporaryPath}", $"replace {RecordPath}"], files.WriteSteps);
        Assert.Null(files.Content(TemporaryPath));
        var record = ReadRecord(files);
        Assert.Equal(time.GetUtcNow(), record.Time);
        Assert.Equal("53c36ae, 0.1.0 (12)", record.Build);
        Assert.Equal(ManagedExceptionEntry.Dispatcher, record.Entry);
        Assert.Equal("System.InvalidOperationException", Assert.Single(record.Exceptions).Type);
    }

    [Fact]
    public void TheSameExceptionFromTwoEntryPointsIsWrittenOnce()
    {
        var files = new FakeFileSystem();
        var recorder = Create(files, new RecordingLog());
        var exception = Thrown(new InvalidOperationException());

        Assert.True(recorder.Record(exception, ManagedExceptionEntry.Dispatcher));
        Assert.False(recorder.Record(exception, ManagedExceptionEntry.NativeBoundary));
        Assert.False(recorder.Record(exception, ManagedExceptionEntry.Thread));

        Assert.Single(files.Replacements);
        Assert.Equal(ManagedExceptionEntry.Dispatcher, ReadRecord(files).Entry);
    }

    [Fact]
    public void TwoExceptionObjectsWithOneKeyAreWrittenOnce()
    {
        var files = new FakeFileSystem();
        var recorder = Create(files, new RecordingLog(), keyOf: KeyOfKeyed);

        Assert.True(recorder.Record(new KeyedException(7), ManagedExceptionEntry.Dispatcher));
        Assert.False(recorder.Record(new KeyedException(7), ManagedExceptionEntry.NativeBoundary));

        Assert.Single(files.Replacements);
    }

    [Fact]
    public void AnOuterExceptionWhoseInnerExceptionHasTheKeyIsWrittenOnce()
    {
        var files = new FakeFileSystem();
        var recorder = Create(files, new RecordingLog(), keyOf: KeyOfKeyed);

        Assert.True(recorder.Record(new KeyedException(7), ManagedExceptionEntry.Dispatcher));
        Assert.False(recorder.Record(new InvalidOperationException("outer", new KeyedException(7)), ManagedExceptionEntry.NativeBoundary));

        Assert.Single(files.Replacements);
    }

    [Fact]
    public void AnExceptionWithAnotherKeyReplacesTheRecord()
    {
        var files = new FakeFileSystem();
        var recorder = Create(files, new RecordingLog(), keyOf: KeyOfKeyed);

        Assert.True(recorder.Record(new KeyedException(7), ManagedExceptionEntry.Dispatcher));
        Assert.True(recorder.Record(new KeyedException(8), ManagedExceptionEntry.NativeBoundary));

        Assert.Equal(2, files.Replacements.Count);
    }

    [Fact]
    public void AnOuterExceptionWhoseInnerExceptionWasRecordedIsNotWritten()
    {
        var files = new FakeFileSystem();
        var recorder = Create(files, new RecordingLog());
        var inner = new ArgumentException("inner");

        Assert.True(recorder.Record(inner, ManagedExceptionEntry.Dispatcher));
        Assert.False(recorder.Record(new InvalidOperationException("outer", inner), ManagedExceptionEntry.NativeBoundary));
        Assert.False(recorder.Record(new IOException("outer", new InvalidOperationException("middle", inner)), ManagedExceptionEntry.Thread));

        Assert.Single(files.Replacements);
        Assert.Equal("System.ArgumentException", ReadRecord(files).Exceptions[0].Type);
    }

    [Fact]
    public void AnotherExceptionReplacesTheRecord()
    {
        var files = new FakeFileSystem();
        var recorder = Create(files, new RecordingLog());

        Assert.True(recorder.Record(new InvalidOperationException(), ManagedExceptionEntry.Dispatcher));
        Assert.True(recorder.Record(new ArgumentException(), ManagedExceptionEntry.Thread));

        Assert.Equal(2, files.Replacements.Count);
        var record = ReadRecord(files);
        Assert.Equal("System.ArgumentException", record.Exceptions[0].Type);
        Assert.Equal(ManagedExceptionEntry.Thread, record.Entry);
    }

    [Fact]
    public void TheCallerIsMainOnTheCreatingThreadAndOtherOnAnyOther()
    {
        var files = new FakeFileSystem();
        var recorder = Create(files, new RecordingLog());

        Assert.True(recorder.Record(new InvalidOperationException(), ManagedExceptionEntry.Dispatcher));
        Assert.True(ReadRecord(files).OnMainThread);

        var other = false;
        var thread = new Thread(() => other = recorder.Record(new ArgumentException(), ManagedExceptionEntry.Thread));
        thread.Start();
        thread.Join();

        Assert.True(other);
        Assert.False(ReadRecord(files).OnMainThread);
    }

    [Fact]
    public async Task ASecondCallFromAnotherThreadReturnsAfterTheRenameAndWritesNothing()
    {
        var files = new FakeFileSystem { HoldWrites = new TaskCompletionSource() };
        var recorder = new ManagedExceptionRecorder(Folder, files, new RecordingLog(), s_build, new FakeTimeProvider(), null, TimeSpan.FromSeconds(60));
        var first = Task.Run(() => recorder.Record(new InvalidOperationException(), ManagedExceptionEntry.Dispatcher), TestContext.Current.CancellationToken);
        WaitForWriteStart(files);

        // On a busy machine the pool can begin the second call late, and one that begins after the first has ended
        // writes a record of its own.
        var begun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = Task.Run(
            () =>
            {
                begun.SetResult();
                return recorder.Record(new ArgumentException(), ManagedExceptionEntry.NativeBoundary);
            },
            TestContext.Current.CancellationToken);
        await begun.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.False(second.IsCompleted);
        Assert.Empty(files.Replacements);
        files.HoldWrites.SetResult();
        Assert.False(await second);
        Assert.True(await first);

        // The second call came back only once the first had renamed its file.
        Assert.Single(files.Replacements);
        Assert.Equal("System.InvalidOperationException", ReadRecord(files).Exceptions[0].Type);
    }

    [Fact]
    public async Task ASecondCallReturnsAfterTheBoundWhenTheHoldOutlastsItAndWritesNothing()
    {
        var files = new FakeFileSystem { HoldWrites = new TaskCompletionSource() };
        var bound = TimeSpan.FromMilliseconds(200);
        var recorder = new ManagedExceptionRecorder(Folder, files, new RecordingLog(), s_build, new FakeTimeProvider(), null, bound);
        var first = Task.Run(() => recorder.Record(new InvalidOperationException(), ManagedExceptionEntry.Dispatcher), TestContext.Current.CancellationToken);
        WaitForWriteStart(files);

        var watch = Stopwatch.StartNew();
        var second = await Task.Run(() => recorder.Record(new ArgumentException(), ManagedExceptionEntry.NativeBoundary), TestContext.Current.CancellationToken);
        watch.Stop();

        Assert.False(second);
        Assert.True(watch.Elapsed >= bound - TimeSpan.FromMilliseconds(20), $"returned after {watch.Elapsed}");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30));
        Assert.Empty(files.Replacements);
        files.HoldWrites.SetResult();
        Assert.True(await first);
        Assert.Single(files.Replacements);
        Assert.Equal("System.InvalidOperationException", ReadRecord(files).Exceptions[0].Type);
    }

    [Fact]
    public void ACallOnTheThreadThatHoldsTheGateReturnsAtOnce()
    {
        var files = new FakeFileSystem();
        var recorder = new ManagedExceptionRecorder(Folder, files, new RecordingLog(), s_build, new FakeTimeProvider(), null, TimeSpan.FromSeconds(60));
        bool? inner = null;
        TimeSpan? took = null;
        files.OnWriteStart = _ =>
        {
            // The write runs on this thread with the gate held: an exception that its own work
            // throws, and that reaches an entry point again, must not wait for the write it is in.
            var watch = Stopwatch.StartNew();
            inner = recorder.Record(new ArgumentException(), ManagedExceptionEntry.NativeBoundary);
            took = watch.Elapsed;
        };

        var outer = recorder.Record(new InvalidOperationException(), ManagedExceptionEntry.Dispatcher);

        Assert.True(outer);
        Assert.False(inner);
        Assert.True(took < TimeSpan.FromSeconds(5));
        Assert.Single(files.Replacements);
        Assert.Equal("System.InvalidOperationException", ReadRecord(files).Exceptions[0].Type);
    }

    [Fact]
    public void AKeyFunctionThatThrowsCountsAsNoKey()
    {
        var files = new FakeFileSystem();
        var recorder = Create(files, new RecordingLog(), keyOf: _ => throw new InvalidOperationException("no key"));
        var exception = new InvalidOperationException();

        Assert.True(recorder.Record(exception, ManagedExceptionEntry.Dispatcher));
        Assert.False(recorder.Record(exception, ManagedExceptionEntry.NativeBoundary));
        Assert.True(recorder.Record(new ArgumentException(), ManagedExceptionEntry.NativeBoundary));

        Assert.Equal(2, files.Replacements.Count);
    }

    [Fact]
    public void AFileSystemThatThrowsLetsNoExceptionOutLogsOneLineAndLeavesNoTemporaryFile()
    {
        var files = new FakeFileSystem { FailNextWrite = true };
        var log = new RecordingLog();
        var recorder = Create(files, log);
        var exception = new InvalidOperationException("secret message");

        Assert.False(recorder.Record(exception, ManagedExceptionEntry.Dispatcher));

        Assert.Null(files.Content(TemporaryPath));
        Assert.Null(files.Content(RecordPath));
        var line = Assert.Single(log.Lines);
        Assert.Equal(LogLevel.Error, line.Level);
        Assert.Equal("Writing the managed exception record failed with IOException.", line.Message);
        Assert.Empty(log.FlushBounds);

        // The exception does not count as recorded, so a later entry point may try again.
        Assert.True(recorder.Record(exception, ManagedExceptionEntry.NativeBoundary));
        Assert.NotNull(files.Content(RecordPath));
    }

    [Fact]
    public void AFailedRenameLeavesNoTemporaryFileAndAFailedDeleteIsCaught()
    {
        var files = new FakeFileSystem { FailReplacements = true };
        var log = new RecordingLog();
        var recorder = Create(files, log);

        Assert.False(recorder.Record(new InvalidOperationException(), ManagedExceptionEntry.Dispatcher));
        Assert.Null(files.Content(TemporaryPath));
        Assert.Equal("Writing the managed exception record failed with IOException.", Assert.Single(log.Lines).Message);

        files.FailDeletes = true;
        Assert.False(recorder.Record(new ArgumentException(), ManagedExceptionEntry.Dispatcher));
        Assert.Equal(2, log.Lines.Count);
    }

    [Fact]
    public void TheLogIsWrittenWithTheTypeAndTheEntryAndFlushedWithItsBound()
    {
        var files = new FakeFileSystem();
        var log = new RecordingLog();
        var recorder = Create(files, log);

        recorder.Record(new GenericProbeException<string>(), ManagedExceptionEntry.NativeBoundary);

        var line = Assert.Single(log.Lines);
        Assert.Equal(LogLevel.Error, line.Level);
        Assert.Equal(
            "An unhandled managed exception was recorded: Paneport.Core.Tests.Diagnostics.GenericProbeException`1, native-boundary.",
            line.Message);
        Assert.Equal([TimeSpan.FromSeconds(1)], log.FlushBounds);
    }

    [Fact]
    public void AFlushThatFailsOrAThrowingLogChangesNothingForTheCaller()
    {
        var files = new FakeFileSystem();
        var log = new RecordingLog { FlushResult = false };
        Assert.True(Create(files, log).Record(new InvalidOperationException(), ManagedExceptionEntry.Dispatcher));

        var throwing = new ThrowingLog();
        Assert.True(Create(new FakeFileSystem(), throwing).Record(new InvalidOperationException(), ManagedExceptionEntry.Dispatcher));
    }

    [Fact]
    public void TheLogNeverHoldsTheMessage()
    {
        var log = new RecordingLog();
        var message = "a made-up " + "message " + Guid.NewGuid().ToString("N");
        Create(new FakeFileSystem(), log).Record(new InvalidOperationException(message), ManagedExceptionEntry.Dispatcher);

        Assert.DoesNotContain(log.Lines, line => line.Message.Contains(message, StringComparison.Ordinal));
    }

    private static ManagedExceptionRecorder Create(FakeFileSystem files, ILog log, Func<Exception, object?>? keyOf = null) =>
        new(Folder, files, log, s_build, new FakeTimeProvider(), keyOf);

    private static object? KeyOfKeyed(Exception exception) => exception is KeyedException keyed ? keyed.Key : null;

    private static ManagedExceptionRecord ReadRecord(FakeFileSystem files)
    {
        var bytes = files.Content(RecordPath);
        Assert.NotNull(bytes);
        var reading = ManagedExceptionRecordFile.Parse(bytes);
        Assert.Equal(CrashRecordStatus.Valid, reading.Status);
        return reading.Record!;
    }

    private static void WaitForWriteStart(FakeFileSystem files) =>
        Assert.True(SpinWait.SpinUntil(() => files.WriteSteps.Contains($"start {TemporaryPath}"), TimeSpan.FromSeconds(30)));

    private static Exception Thrown(Exception exception)
    {
        try
        {
            throw exception;
        }
        catch (Exception caught)
        {
            return caught;
        }
    }

    // An exception that the key function gives a key, as the iOS head does for an ObjCException.
    private sealed class KeyedException(int key) : Exception
    {
        public int Key { get; } = key;
    }

    private sealed class ThrowingLog : IFlushableLog
    {
        public void Write(LogLevel level, string source, string message) => throw new InvalidOperationException("The log fails.");

        public bool Flush(TimeSpan bound) => throw new InvalidOperationException("The log fails.");
    }
}
