// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Runtime.CompilerServices;
using Paneport.Core.Diagnostics;
using Paneport.Core.Logging;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Diagnostics;

// S2.4.1: the entry points of Paneport.Core, on CoreCLR. A thread that ends with an exception
// leaves a record, in a child process that the failure ends; a task that faulted and that nothing
// observed leaves one log line and no record.
public sealed class ManagedExceptionEventsTests
{
    private static readonly BuildStamp s_build = new("53c36ae", "0.1.0 (12)", "Debug", "CoreCLR", "JIT", "off", "static");

    [Fact]
    public async Task AWorkerThatThrowsLeavesOneRecordAndTheProcessEndsWithAFailure()
    {
        using var folder = new TemporaryFolder();
        var start = new ProcessStartInfo
        {
            FileName = Environment.ProcessPath!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        // Under the dotnet host, the process is the host and the assembly is its argument.
        if (string.Equals(Path.GetFileNameWithoutExtension(start.FileName), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            start.ArgumentList.Add(typeof(ChildProcessCases).Assembly.Location);
        }

        start.Environment[ChildProcessCases.CaseVariable] = ChildProcessCases.WorkerThreadThrows;
        start.Environment[ChildProcessCases.FolderVariable] = folder.Path;
        start.Environment["DOTNET_DbgEnableMiniDump"] = "0";

        using var child = Process.Start(start)!;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(90));
        var output = child.StandardOutput.ReadToEndAsync(timeout.Token);
        var errors = child.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await child.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            child.Kill(entireProcessTree: true);
            throw;
        }

        _ = await output;
        _ = await errors;
        Assert.NotEqual(0, child.ExitCode);
        Assert.NotEqual(ChildProcessCases.CaseDidNotFailExitCode, child.ExitCode);
        Assert.Equal([ManagedExceptionRecordFile.FileName], Directory.EnumerateFiles(folder.Path).Select(Path.GetFileName));
        var reading = ManagedExceptionRecordFile.Parse(await File.ReadAllBytesAsync(folder.FileOf(ManagedExceptionRecordFile.FileName), TestContext.Current.CancellationToken));
        Assert.Equal(CrashRecordStatus.Valid, reading.Status);
        var record = reading.Record!;
        Assert.Equal(ManagedExceptionEntry.Thread, record.Entry);
        Assert.False(record.OnMainThread);
        Assert.Equal(typeof(ChildProbeException).FullName, Assert.Single(record.Exceptions).Type);
        Assert.Equal("child, 0.0.0 (0)", record.Build);
    }

    [Fact]
    public void AFaultedTaskThatNothingObservedLeavesOneLogLineWithTypesOnlyAndNoRecord()
    {
        var files = new FakeFileSystem();
        var log = new RecordingLog();
        var recorder = new ManagedExceptionRecorder("/container/crash", files, log, s_build, new FakeTimeProvider());
        using var events = ManagedExceptionEvents.Install(recorder, log);
        var secret = "secret-" + Guid.NewGuid().ToString("N");

        FaultATask(secret);

        var lines = WaitForLines(log, nameof(UnobservedProbeException));
        var line = Assert.Single(lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Equal(
            $"A task faulted, and nothing observed its exception: {typeof(UnobservedProbeException).FullName}.",
            line.Message);
        Assert.DoesNotContain(secret, line.Message, StringComparison.Ordinal);
        Assert.Empty(files.Replacements);
        Assert.Null(files.Content("/container/crash/" + ManagedExceptionRecordFile.FileName));
    }

    [Fact]
    public void ATaskWithManyInnerExceptionsLogsFourTypesAndTheCountOfTheRest()
    {
        var log = new RecordingLog();
        var recorder = new ManagedExceptionRecorder("/container/crash", new FakeFileSystem(), log, s_build, new FakeTimeProvider());
        using var events = ManagedExceptionEvents.Install(recorder, log);

        FaultSixTasksAsOne();

        var line = Assert.Single(WaitForLines(log, nameof(ManyProbeException)));
        var type = typeof(ManyProbeException).FullName;
        Assert.Equal(
            $"A task faulted, and nothing observed its exception: {type}, {type}, {type}, {type}, and 2 more.",
            line.Message);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void FaultATask(string message) => _ = Task.FromException(new UnobservedProbeException(message));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void FaultSixTasksAsOne() =>
        _ = Task.WhenAll(Enumerable.Range(0, 6).Select(index => Task.FromException(new ManyProbeException(index.ToString(System.Globalization.CultureInfo.InvariantCulture)))));

    // The unobserved event comes from the finalizer, after a collection; one collection may not be
    // enough, so the test collects until the line shows or the time is up.
    private static IReadOnlyList<LogLine> WaitForLines(RecordingLog log, string typeName)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < TimeSpan.FromSeconds(60))
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            var lines = log.Lines.Where(line => line.Message.Contains(typeName, StringComparison.Ordinal)).ToList();
            if (lines.Count > 0)
            {
                // Gives a second line, if one were coming, a moment to show.
                Thread.Sleep(100);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                return [.. log.Lines.Where(line => line.Message.Contains(typeName, StringComparison.Ordinal))];
            }

            Thread.Sleep(50);
        }

        return [];
    }

    private sealed class UnobservedProbeException(string message) : Exception(message);

    private sealed class ManyProbeException(string message) : Exception(message);
}
