// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;

namespace Paneport.Core.Sessions;

// Follows the processes of a session on the Direct path through the host's events: whether the program that
// the app launched started others, which keep the session when it ends (C-0005 section 2), and which exit
// code says how the game ended. The launched program is the one process without a parent, so its events need
// no handle, which the launch call can return only after them.
internal sealed class GameProcessTracker(TimeProvider time)
{
    // How soon after its game a launcher that waited for it has ended.
    public static readonly TimeSpan WaitSpan = TimeSpan.FromSeconds(10);

    private long? _lastExitCode;
    private long _lastExitAt;

    // Whether the launched program ran. A launch that failed reports an exit without a start.
    public bool ProgramStarted { get; private set; }

    // The exit code of the launched program, once it ended.
    public long? ProgramExitCode { get; private set; }

    // Whether the launched program, or one that it started, started another one.
    public bool HasChildren { get; private set; }

    // How the game ended, as far as an exit code can say it. A launcher ends with 0 once its game runs or
    // has ended, so the title's program that ended last then speaks for the game. When that is the launched
    // program itself, it can be a launcher that waited for its game, so a crash that came just before its end
    // counts. An earlier crash, or another code, can be that of a tool of the game, and does not. Any other
    // code of the launched program counts, because a crash reporter that it started can end after it, with 0.
    // A helper's code never counts, since the session ends a helper.
    public long? ExitCode => HasChildren && ProgramExitCode is null or 0 ? _lastExitCode : ProgramExitCode;

    public void Observe(HostEventInfo hostEvent)
    {
        switch (hostEvent.Kind)
        {
            case SessionEvents.ProcessStarted:
                ProgramStarted |= hostEvent.Parent == 0;
                break;
            case SessionEvents.ProcessExited:
                if (hostEvent.Parent == 0)
                {
                    ProgramExitCode = hostEvent.Code;
                }

                var waitedForACrash = hostEvent is { Parent: 0, Code: 0 }
                    && IsError(_lastExitCode)
                    && time.GetElapsedTime(_lastExitAt) <= WaitSpan;
                if (hostEvent.Role != ProgramRole.Helper && !waitedForACrash)
                {
                    _lastExitCode = hostEvent.Code;
                    _lastExitAt = time.GetTimestamp();
                }

                break;
            default:
                return;
        }

        HasChildren |= hostEvent.Parent != 0;
    }

    // Whether the code is one that Windows gives a program that crashed: a breakpoint, or a status of severity
    // error, with those of C++ and .NET exceptions (0xE...). The codes above are the negative numbers with which
    // programs end themselves and each other, as -1 of .NET's Process.Kill.
    private static bool IsError(long? code) => code is 0x80000003 or (>= 0xC0000000 and < 0xF0000000);
}
