// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Logging;

namespace Paneport.Core.Jit;

/// <summary>
/// The app's side of the JIT request protocol (C-0006 section 3): it opens StikDebug for the user,
/// follows the host's JIT state, and asks for the pool when the broker has attached. The head
/// creates one for the life of the app, and the JIT setup screen and the Settings page follow it.
/// </summary>
/// <remarks>
/// <para>
/// Every member runs on the UI thread, where the host delivers its events
/// (<see cref="IRuntimeHost.EventReceived"/>). No call lets a <see cref="NativeHostException"/>
/// escape: a refused call is logged with its status name and the state is read again. The log
/// holds state and status names only. It never holds the URL, the bundle identifier or the
/// process identifier, because the URL holds the re-signed bundle identifier (C-0012 section 4).
/// </para>
/// <para>
/// The flow asks for the pool once for each entry into <see cref="JitState.DebuggerAttached"/>,
/// whether it sees the attach in a host event or in a reading on the return to the foreground.
/// The pool is never asked for while the state is another.
/// </para>
/// </remarks>
public sealed class JitFlow
{
    /// <summary>The most entries that <see cref="Timeline"/> keeps; the oldest go first.</summary>
    public const int TimelineLimit = 64;

    private const string LogSource = nameof(JitFlow);

    private readonly IRuntimeHost _host;
    private readonly IUrlOpener _opener;
    private readonly string? _bundleIdentifier;
    private readonly int _processId;
    private readonly TimeProvider _time;
    private readonly ILog _log;
    private readonly List<JitTimelineEntry> _timeline = [];
    private bool _poolRequested;
    private bool _readFailureLogged;
    private bool _noteFailureLogged;

    /// <summary>Creates the flow, reads the state once and follows the host's events.</summary>
    /// <param name="host">The runtime host.</param>
    /// <param name="opener">Opens StikDebug's URL.</param>
    /// <param name="verifiedBuilds">The iOS builds on which the protocol was verified.</param>
    /// <param name="bundleIdentifier">
    /// The app's bundle identifier, or null when the system gave none; Enable JIT then fails without
    /// a call to the host. It is never shown or logged.
    /// </param>
    /// <param name="processId">The app's process identifier, which is never shown or logged.</param>
    /// <param name="time">The clock of the timeline.</param>
    /// <param name="log">The log.</param>
    public JitFlow(
        IRuntimeHost host,
        IUrlOpener opener,
        VerifiedIosBuilds verifiedBuilds,
        string? bundleIdentifier,
        int processId,
        TimeProvider time,
        ILog log)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(opener);
        ArgumentNullException.ThrowIfNull(verifiedBuilds);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _host = host;
        _opener = opener;
        VerifiedBuilds = verifiedBuilds;
        _bundleIdentifier = bundleIdentifier;
        _processId = processId;
        _time = time;
        _log = log;
        _host.EventReceived += OnHostEvent;
        Refresh();
    }

    /// <summary>Raised on the UI thread when the status, whether it can be read, or <see cref="Opening"/> or <see cref="OpenFailed"/> changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets the iOS builds on which the protocol was verified.</summary>
    public VerifiedIosBuilds VerifiedBuilds { get; }

    /// <summary>Gets the status that the last successful reading gave, or null when no reading has worked: an older host, or no host.</summary>
    public JitStatus? Status { get; private set; }

    /// <summary>
    /// Gets or sets the pool size that the flow asks for once a debugger is attached (C-0006
    /// section 4): the default, or the size of the title that is about to start. A pool that is
    /// already mapped keeps its size.
    /// </summary>
    public uint PoolMiB { get; set; } = JitPool.DefaultMiB;

    /// <summary>Gets whether Enable JIT is asking the system to open StikDebug.</summary>
    public bool Opening { get; private set; }

    /// <summary>
    /// Gets whether the last attempt to open StikDebug failed: the system refused, or the request
    /// could not be built. A host that refuses the call leaves it false, because iOS was not asked.
    /// </summary>
    public bool OpenFailed { get; private set; }

    /// <summary>
    /// Gets the states of this launch, oldest first, with the time at which the app learned of each,
    /// up to <see cref="TimelineLimit"/> entries: the first reading, then one entry for each of the
    /// host's events. A later reading adds none, because it can overtake the events still queued.
    /// </summary>
    public IReadOnlyList<JitTimelineEntry> Timeline => [.. _timeline];

    /// <summary>
    /// Opens StikDebug with the request of C-0006 section 3 step 2. It tells the host right
    /// before it asks the system, and tells it again when the system refuses. It does nothing while
    /// an earlier call is still waiting for the system.
    /// </summary>
    /// <returns>A task that completes when the system has answered; it never fails.</returns>
    public async Task EnableAsync()
    {
        if (Opening)
        {
            return;
        }

        Opening = true;
        OpenFailed = false;
        RaiseChanged();
        var opened = false;
        var told = false;
        var refusedByHost = false;
        try
        {
            var url = StikDebugRequest.Build(_bundleIdentifier ?? string.Empty, _processId);
            _host.SetJitEnablerOpened(true);
            told = true;
            opened = await _opener.OpenAsync(url);
        }
        catch (NativeHostException exception) when (!told)
        {
            refusedByHost = true;
            _log.Write(LogLevel.Warning, LogSource, $"Telling the host about the enabler failed ({exception.Status}).");
        }
        catch (ArgumentException)
        {
            _log.Write(LogLevel.Warning, LogSource, "The app has no bundle identifier or process identifier to name in the request.");
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Opening StikDebug failed with {exception.GetType().Name}.");
        }

        if (!opened && told)
        {
            TakeBack();
        }

        OpenFailed = !opened && !refusedByHost;
        if (OpenFailed)
        {
            _log.Write(LogLevel.Warning, LogSource, "StikDebug was not opened.");
        }

        Opening = false;
        Refresh();
        RaiseChanged();
    }

    /// <summary>
    /// Tells the host that the app is in the foreground, so that it reads the debugger flags again,
    /// then reads the state (C-0006 section 3 step 1). The JIT setup page calls it once a second
    /// while the state is not enabled; a refusal is logged once until a call works again.
    /// </summary>
    public void NoteForeground()
    {
        try
        {
            _host.NoteJitForeground();
            _noteFailureLogged = false;
        }
        catch (NativeHostException exception)
        {
            if (!_noteFailureLogged)
            {
                _noteFailureLogged = true;
                LogRefused("Noting the foreground", exception);
            }
        }

        Refresh();
    }

    /// <summary>
    /// Reads the state as the host last recorded it; the host reads the debugger flags afresh in
    /// <see cref="NoteForeground"/>. It raises <see cref="Changed"/> when the reading differs from the last one,
    /// and asks for the pool when the reading is <see cref="JitState.DebuggerAttached"/> and the
    /// flow has not asked for this entry. A reading that fails leaves <see cref="Status"/> null.
    /// </summary>
    public void Refresh()
    {
        JitStatus? status;
        try
        {
            status = _host.GetJitStatus();
            _readFailureLogged = false;
        }
        catch (NativeHostException exception)
        {
            if (!_readFailureLogged)
            {
                _readFailureLogged = true;
                LogRefused("Reading the JIT state", exception);
            }

            status = null;
        }

        var changed = status != Status;
        Status = status;
        if (status is { } read)
        {
            if (read.State != JitState.DebuggerAttached)
            {
                _poolRequested = false;
            }

            if (_timeline.Count == 0)
            {
                Observe(read.State);
            }
        }

        if (changed)
        {
            RaiseChanged();
        }

        if (status is { State: JitState.DebuggerAttached } && !_poolRequested)
        {
            RequestPool();
        }
    }

    // A host event, on the UI thread. The state that the event names goes into the timeline even
    // when the reading that follows already shows a later one.
    private void OnHostEvent(object? sender, HostEventInfo hostEvent)
    {
        if (hostEvent.Kind != JitPool.StateChangedEvent)
        {
            return;
        }

        if (hostEvent.Code is >= (int)JitState.NotDebugged and <= (int)JitState.Failed)
        {
            var state = (JitState)(int)hostEvent.Code;
            if (state != JitState.DebuggerAttached)
            {
                _poolRequested = false;
            }

            Observe(state);
        }

        Refresh();
    }

    // Adds a state to the timeline when it differs from the last.
    private void Observe(JitState state)
    {
        if (_timeline.Count > 0 && _timeline[^1].State == state)
        {
            return;
        }

        _timeline.Add(new JitTimelineEntry(_time.GetUtcNow(), state));
        if (_timeline.Count > TimelineLimit)
        {
            _timeline.RemoveAt(0);
        }

        _log.Write(LogLevel.Information, LogSource, $"The JIT state is {state}.");
    }

    private void RequestPool()
    {
        _poolRequested = true;
        try
        {
            _host.RequestJitPool(PoolMiB);
            _log.Write(LogLevel.Information, LogSource, $"Asked for a pool of {PoolMiB} MiB.");
        }
        catch (NativeHostException exception)
        {
            // The state may have moved on since the reading, so the host refuses the call; the
            // next reading shows where it stands.
            LogRefused("Asking for the pool", exception);
            Refresh();
        }
    }

    private void TakeBack()
    {
        try
        {
            _host.SetJitEnablerOpened(false);
        }
        catch (NativeHostException exception)
        {
            LogRefused("Taking the enabler back", exception);
        }
    }

    private void LogRefused(string what, NativeHostException exception) =>
        _log.Write(LogLevel.Warning, LogSource, $"{what} failed ({exception.Status}).");

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
