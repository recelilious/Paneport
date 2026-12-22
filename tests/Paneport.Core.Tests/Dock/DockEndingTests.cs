// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Sessions;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// S8.0.1: which code counts at the end of a Dock session (docs/design/dock-host.md section 6), as a
// function of the facts and through the host's events.
public sealed class DockEndingTests
{
    private const ulong Host = 7;
    private const ulong Title = 8;
    private const ulong Second = 9;
    private const ulong Helper = 10;
    private const ulong TitleMark = 1;

    private static DockEnding Ending(
        bool stopped = false, bool ran = false, long? title = null, long? host = null, bool hostFirst = false, long status = 0) =>
        new(stopped, ran, title, host, hostFirst, status);

    [Fact]
    public void BeforeATitleRanTheDockHostsCodeCounts()
    {
        var ending = Ending(host: 73, status: -5);

        Assert.Equal(DockTexts.DescribeExit(73), ending.Describe());
        Assert.Equal(73, ending.ExitCode);
    }

    [Fact]
    public void OnceATitleRanItsLastExitCountsAndTheDockHostsCodeMeansNothing()
    {
        var ending = Ending(ran: true, title: 3, host: 73);

        Assert.Equal("The game ended with exit code 3.", ending.Describe());
        Assert.Equal(3, ending.ExitCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStopByThePlayerIsNoFaultWhateverTheDockHostSaid(bool ran)
    {
        var ending = Ending(stopped: true, ran: ran, title: ran ? 1 : null, host: 71);

        Assert.Equal("The game was quit.", ending.Describe());
        Assert.Null(ending.ExitCode);
    }

    [Fact]
    public void ADockHostThatEndedFirstIsNamedAfterTheGame() => Assert.Equal(
        "The game ended." + Environment.NewLine
        + "Steam's part of this game stopped while you played. Achievements and online features may be missing from this session.",
        Ending(ran: true, title: 0, host: 0xC0000005, hostFirst: true).Describe());

    [Fact]
    public void ASessionThatEndedWithoutAnyExitSaysSo()
    {
        Assert.Equal("The Windows session ended.", Ending().Describe());
        Assert.Equal("The Windows session ended with status -4.", Ending(status: -4).Describe());
        Assert.Equal("The Windows session ended with status -4.", Ending(ran: true, host: 0, status: -4).Describe());
    }

    [Fact]
    public void TheTrackerTakesTheTitlesLastProcess()
    {
        var tracker = Tracker();
        Started(tracker, Title);
        Started(tracker, Second);
        Exited(tracker, Title, 0);
        Exited(tracker, Second, 5);
        Exited(tracker, Host, 1);
        End(tracker);

        Assert.True(tracker.SessionEnded);
        Assert.Equal(new DockEnding(false, true, 5, 1, false, 0), tracker.Ending(playerStopped: false));
    }

    [Fact]
    public void TheTrackerSeesTheDockHostEndBeforeTheTitle()
    {
        var tracker = Tracker();
        Started(tracker, Title);
        Exited(tracker, Host, 0xC0000005);
        Exited(tracker, Title, 0);
        End(tracker);

        Assert.Equal(new DockEnding(false, true, 0, 0xC0000005, true, 0), tracker.Ending(playerStopped: false));
    }

    // Between two processes of a title, such as a launcher and its game, the host may end by itself.
    [Fact]
    public void AHelperIsNoProcessOfTheTitle()
    {
        var tracker = Tracker();
        tracker.Observe(new HostEventInfo(SessionEvents.ProcessStarted, 0, Helper, 0));
        Exited(tracker, Helper, 9);
        Exited(tracker, Host, 72);
        End(tracker);

        Assert.False(tracker.TitleRan);
        Assert.Equal(new DockEnding(false, false, null, 72, false, 0), tracker.Ending(playerStopped: false));
    }

    // The Dock host's exit can arrive before the launch call has returned its handle.
    [Fact]
    public void AnExitThatArrivesBeforeTheHandleIsKept()
    {
        var tracker = new DockSessionTracker(IsTitle);
        Exited(tracker, Host, 67);
        End(tracker);
        Assert.Null(tracker.Ending(playerStopped: false).HostExitCode);

        tracker.HostProcess = Host;

        Assert.Equal(67, tracker.Ending(playerStopped: false).ExitCode);
    }

    private static bool IsTitle(HostEventInfo hostEvent) => hostEvent.Address == TitleMark;

    private static DockSessionTracker Tracker() => new(IsTitle) { HostProcess = Host };

    private static void Started(DockSessionTracker tracker, ulong handle) =>
        tracker.Observe(new HostEventInfo(SessionEvents.ProcessStarted, 0, handle, TitleMark));

    private static void Exited(DockSessionTracker tracker, ulong handle, long code) =>
        tracker.Observe(new HostEventInfo(SessionEvents.ProcessExited, code, handle, 0));

    private static void End(DockSessionTracker tracker) =>
        tracker.Observe(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
}
