// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Sessions;

namespace Paneport.Core.Dock;

// Follows the processes of one Dock session through the host's events: which of them are the title's,
// and whether the Dock host or the title ended first. The Dock host's handle is known only once the
// launch call has returned, and its events can arrive before that, so each exit is kept with what
// was running then.
internal sealed class DockSessionTracker(Func<HostEventInfo, bool> isTitleProcess)
{
    private readonly HashSet<ulong> _runningTitles = [];
    private readonly Dictionary<ulong, (long Code, bool TitleWasRunning)> _exits = [];
    private long? _titleExitCode;
    private long _sessionStatus;

    // The handle of the Dock host, once the launch call has returned it.
    public ulong? HostProcess { get; set; }

    public bool TitleRan { get; private set; }

    public bool SessionEnded { get; private set; }

    public void Observe(HostEventInfo hostEvent)
    {
        switch (hostEvent.Kind)
        {
            case SessionEvents.ProcessStarted when isTitleProcess(hostEvent):
                TitleRan = true;
                _runningTitles.Add(hostEvent.Handle);
                break;
            case SessionEvents.ProcessExited when _runningTitles.Remove(hostEvent.Handle):
                _titleExitCode = hostEvent.Code;
                break;
            case SessionEvents.ProcessExited:
                _exits[hostEvent.Handle] = (hostEvent.Code, _runningTitles.Count > 0);
                break;
            case SessionEvents.SessionEnded:
                SessionEnded = true;
                _sessionStatus = hostEvent.Code;
                break;
        }
    }

    public DockEnding Ending(bool playerStopped)
    {
        (long Code, bool TitleWasRunning)? host =
            HostProcess is { } handle && _exits.TryGetValue(handle, out var exit) ? exit : null;
        return new DockEnding(
            playerStopped, TitleRan, _titleExitCode, host?.Code, host?.TitleWasRunning ?? false, _sessionStatus);
    }
}
