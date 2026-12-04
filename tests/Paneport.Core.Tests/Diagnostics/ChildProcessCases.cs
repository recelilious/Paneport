// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using Paneport.Core.Diagnostics;
using Paneport.Core.Storage;
using Paneport.Tests.Fakes;

namespace Paneport.Core.Tests.Diagnostics;

// Cases that must end a process, which a test cannot do to its own. The test assembly is an
// executable, so a test starts it again with the case's name and a folder in two environment
// variables; the module initializer then starts the case on a thread of its own, and the process
// ends in the case's failure while the test platform is still starting. A normal run, with no
// variable, is not touched.
//
// The case runs on its own thread because the runtime holds back every other thread that runs
// code of this assembly until the module initializer has returned; so the initializer starts the
// thread and returns, and the thread begins when the main thread leaves the initializer.
internal static class ChildProcessCases
{
    public const string CaseVariable = "PANEPORT_TEST_CHILD_CASE";
    public const string FolderVariable = "PANEPORT_TEST_CHILD_FOLDER";
    public const string WorkerThreadThrows = "worker-thread-throws";

    // The exit code of a child whose case did not end it in time, which the test treats as a failure.
    public const int CaseDidNotFailExitCode = 3;

    private static readonly TimeSpan s_watchdog = TimeSpan.FromSeconds(30);

    [ModuleInitializer]
    internal static void RunWhenStartedAsChild()
    {
        var name = Environment.GetEnvironmentVariable(CaseVariable);
        var folder = Environment.GetEnvironmentVariable(FolderVariable);
        if (name != WorkerThreadThrows || string.IsNullOrEmpty(folder))
        {
            return;
        }

        // Created on the main thread, as the app does.
        var build = new BuildStamp("child", "0.0.0 (0)", "Debug", "CoreCLR", "JIT", "off", "static");
        var log = new RecordingLog();
        var recorder = new ManagedExceptionRecorder(folder, new PhysicalFileSystem(), log, build, TimeProvider.System);
        _ = ManagedExceptionEvents.Install(recorder, log);

        new Thread(() => throw new ChildProbeException()) { IsBackground = true }.Start();
        new Thread(() =>
        {
            Thread.Sleep(s_watchdog);
            Environment.Exit(CaseDidNotFailExitCode);
        })
        { IsBackground = true }.Start();
    }
}

// The exception that a child's worker thread throws.
internal sealed class ChildProbeException : Exception;
