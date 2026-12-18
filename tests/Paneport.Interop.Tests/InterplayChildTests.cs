// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers.Binary;
using System.Diagnostics;
using System.Reflection;
using Xunit;

namespace Paneport.Interop.Tests;

// Scenario 8 of the interplay suite (docs/design/coreclr-signals.md section 14): a native fault
// inside a host call that a managed thread makes ends the process and leaves the crash record of
// C-0005 section 2. The fault ends the process, so each case runs in a child: this assembly again,
// asked for ChildFaults alone, with the fault named in an environment variable. In a normal run
// ChildFaults returns at once.
public sealed class InterplayChildTests
{
    private const string ChildVariable = "PANEPORT_INTERPLAY_CHILD";
    private const int ChildTimeoutMilliseconds = 120_000;

    // The signals of macOS: a read of a page without protection is SIGSEGV or, as macOS reports a
    // protection failure, SIGBUS; abort() is SIGABRT.
    private const int Sigabrt = 6;
    private const int Sigbus = 10;
    private const int Sigsegv = 11;

    private const int RecordSize = 160;
    private const int RecordSignalOffset = 20;
    private const int RecordFlagsOffset = 48;

    [Fact]
    public void ChildFaults()
    {
        var name = Environment.GetEnvironmentVariable(ChildVariable);
        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        var kind = Enum.Parse<HostFaultKind>(name);
        var thread = new Thread(() => HostTestExports.PlantFault(kind)) { Name = "Managed thread of the child" };
        thread.Start();
        thread.Join();

        // The fault ends the process, so a return is a failure.
        Assert.Fail($"The {kind} fault of the child did not end the process.");
    }

    [Theory]
    [InlineData(HostFaultKind.Unregistered, Sigsegv, Sigbus)]
    [InlineData(HostFaultKind.Abort, Sigabrt, Sigabrt)]
    public async Task ANativeFaultInAHostCallEndsTheProcessAndLeavesItsRecord(HostFaultKind kind, int first, int second)
    {
        var folder = Directory.CreateTempSubdirectory("paneport-interplay-child-").FullName;
        try
        {
            using var child = StartChild(kind, folder);
            var output = child.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(ChildTimeoutMilliseconds);
            try
            {
                await child.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                child.Kill(entireProcessTree: true);
                Assert.Fail($"The child of the {kind} fault did not end.");
            }

            var childOutput = await output;

            // The runtime and the dispatcher end the process by the signal or by an exit code,
            // but it ends abnormally, and never as a passed run.
            Assert.NotEqual(0, child.ExitCode);
            var recordPath = Path.Combine(folder, "crash-record.bin");
            Assert.True(File.Exists(recordPath), $"The child left no record. Its output: {childOutput}");

            var record = File.ReadAllBytes(recordPath);
            Assert.Equal(RecordSize, record.Length);
            Assert.Equal("PPCR"u8.ToArray(), record[..4]);
            Assert.Equal(0, record[RecordFlagsOffset] & 1);
            var signal = BinaryPrimitives.ReadInt32LittleEndian(record.AsSpan(RecordSignalOffset));
            Assert.True(signal == first || signal == second, $"The record names signal {signal}.");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // Starts this assembly's test program, with the filter that runs ChildFaults alone. The
    // program is an executable of its own, or a library that dotnet runs.
    private static Process StartChild(HostFaultKind kind, string crashFolder)
    {
        var processPath = Environment.ProcessPath
            ?? throw new InvalidOperationException("The test program has no path.");
        var start = new ProcessStartInfo(processPath)
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        if (string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        }

        start.ArgumentList.Add("--filter-method");
        start.ArgumentList.Add("*InterplayChildTests.ChildFaults");
        start.Environment[ChildVariable] = kind.ToString();
        start.Environment[HostFixture.CrashFolderVariable] = crashFolder;
        return Process.Start(start) ?? throw new InvalidOperationException("The child did not start.");
    }
}
