// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Sessions;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// S8.1.4: which processes a session had, and which exit code says how the game ended.
public sealed class GameProcessTrackerTests
{
    private const ulong Program = 1;
    private const long Crash = 0xC0000005;

    private readonly GameProcessTracker _tracker = new();

    [Fact]
    public void BeforeAnyEventNothingIsKnown()
    {
        Assert.False(_tracker.ProgramStarted);
        Assert.False(_tracker.HasChildren);
        Assert.Null(_tracker.ProgramExitCode);
        Assert.Null(_tracker.ExitCode);
    }

    [Fact]
    public void AProgramAloneSpeaksForItself()
    {
        Start(Program);
        Assert.True(_tracker.ProgramStarted);
        Assert.Null(_tracker.ExitCode);

        Exit(Program, 3);

        Assert.False(_tracker.HasChildren);
        Assert.Equal(3, _tracker.ProgramExitCode);
        Assert.Equal(3, _tracker.ExitCode);
    }

    // A launch that failed reports an exit and no start.
    [Fact]
    public void AnExitWithoutAStartIsNoRun()
    {
        Exit(Program, 1);

        Assert.False(_tracker.ProgramStarted);
        Assert.Equal(1, _tracker.ProgramExitCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AStartOrAnExitWithAParentShowsAChild(bool started)
    {
        Start(Program);
        if (started)
        {
            Start(2, Program);
        }
        else
        {
            Exit(2, 1, Program);
        }

        Assert.True(_tracker.HasChildren);
        Assert.Null(_tracker.ProgramExitCode);
    }

    // The game ends after its launcher, and also one that a program of the game started counts.
    [Fact]
    public void AfterALauncherThatEndedWithZeroTheLastProgramOfTheTitleCounts()
    {
        Start(Program);
        Start(2, Program);
        Exit(Program, 0);
        Assert.Equal(0, _tracker.ExitCode);

        Start(3, 2);
        Exit(3, 4, 2);
        Assert.Equal(4, _tracker.ExitCode);
        Exit(2, Crash, Program);

        Assert.Equal(0, _tracker.ProgramExitCode);
        Assert.Equal(Crash, _tracker.ExitCode);
    }

    // A launcher that waits for its game ends after it, with 0. It hides no crash of the game, and a tool
    // that ended with a code of its own says nothing of the game.
    [Theory]
    [InlineData(Crash, Crash)]
    [InlineData(4, 0)]
    [InlineData(0, 0)]
    public void AfterALauncherThatWaitedOnlyACrashCounts(long last, long expected)
    {
        Start(Program);
        Start(2, Program);
        Exit(2, last, Program);
        Exit(Program, 0);

        Assert.Equal(0, _tracker.ProgramExitCode);
        Assert.Equal(expected, _tracker.ExitCode);
    }

    // A crash reporter ends after the game that crashed, with 0.
    [Fact]
    public void ACrashOfTheLaunchedProgramCountsOverWhatEndedAfterIt()
    {
        Start(Program);
        Start(2, Program);
        Exit(Program, Crash);
        Exit(2, 0, Program);

        Assert.Equal(Crash, _tracker.ExitCode);
    }

    // The session ends its helpers, with a code that says nothing of the game.
    [Fact]
    public void AHelpersExitCodeNeverCounts()
    {
        Start(Program);
        Start(2, Program);
        Start(3, Program, ProgramRole.Helper);
        Exit(Program, 0);
        Exit(2, 6, Program);
        Exit(3, 1, Program, ProgramRole.Helper);

        Assert.True(_tracker.HasChildren);
        Assert.Equal(6, _tracker.ExitCode);
    }

    [Fact]
    public void TheEndOfTheSessionAndOtherEventsAreNoProcesses()
    {
        _tracker.Observe(new HostEventInfo(SessionEvents.SessionEnded, 5, 0, 0, LeftBehind: 1));
        _tracker.Observe(new HostEventInfo(17, 5, 9, 0, Parent: 3));

        Assert.False(_tracker.HasChildren);
        Assert.Null(_tracker.ExitCode);
    }

    private void Start(ulong process, ulong parent = 0, ProgramRole role = ProgramRole.Title) =>
        _tracker.Observe(new HostEventInfo(SessionEvents.ProcessStarted, 0, process, 0, parent, Role: role));

    private void Exit(ulong process, long code, ulong parent = 0, ProgramRole role = ProgramRole.Title) =>
        _tracker.Observe(new HostEventInfo(SessionEvents.ProcessExited, code, process, 0, parent, Role: role));
}
