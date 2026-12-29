// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.Memory;

namespace Paneport.Core.Hosting;

/// <summary>
/// The host adapter: the native host of C-0005, through Paneport.Interop, as the app's
/// <see cref="IRuntimeHost"/>. <see cref="HostStartup"/> creates it once the host has started.
/// </summary>
/// <remarks>
/// The host's handlers run on the host event thread. They never wait for the UI thread: an event
/// and a log line go into one queue, which the UI thread drains in order (<see cref="HostFeed"/>);
/// a log line also goes to the log, which accepts any thread (interop.md section 5), but for the
/// lines that the host took from descriptor 2, whose only place is the session's record, and for the
/// programs' lines once <see cref="TakeProgramLines"/> gave them to a receiver.
/// </remarks>
public sealed class NativeRuntimeHost : IRuntimeHost
{
    /// <summary>The name that Diagnostics shows for the native host.</summary>
    public const string NativeImplementationName = "Native host (paneport_host)";

    /// <summary>The log's source for the lines of the host and of the runtime itself.</summary>
    internal const string LogSource = "Host";

    /// <summary>The log's source for the lines that a program can have made.</summary>
    internal const string ProgramLogSource = "Program";

    /// <summary>
    /// The log's source for both in builds before these two: a program's lines were in every app's log then.
    /// </summary>
    internal const string OldLogSource = "NativeHost";


    private readonly INativeHost _host;
    private readonly ILog _log;
    private readonly HostFeed _feed;
    private readonly bool _logCaptured;
    private ProgramLines? _programLines;

    /// <summary>Creates the adapter over a host that has started.</summary>
    /// <param name="host">The host's calls.</param>
    /// <param name="abiVersion">The version that the host reported at startup.</param>
    /// <param name="dispatcher">Runs work on the UI thread.</param>
    /// <param name="log">The log, which receives the host's lines and the handlers' failures.</param>
    /// <param name="logCaptured">
    /// Whether the log receives the lines that a program can have made too (<see cref="HostLogEntry.IsFromProgram"/>).
    /// </param>
    public NativeRuntimeHost(
        INativeHost host, HostAbiVersion abiVersion, IUiDispatcher dispatcher, ILog log, bool logCaptured = false)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(log);
        _host = host;
        _log = log;
        _logCaptured = logCaptured;
        _feed = new HostFeed(dispatcher, DeliverLines, Deliver);
        AbiVersion = abiVersion;
    }

    /// <inheritdoc />
    public event EventHandler<HostEventInfo>? EventReceived;

    /// <inheritdoc />
    public event EventHandler<IReadOnlyList<HostLogEntry>>? LinesReceived;

    /// <inheritdoc />
    public string ImplementationName => NativeImplementationName;

    /// <inheritdoc />
    public HostAbiVersion AbiVersion { get; }

    /// <inheritdoc />
    public HostAbiVersion BindingsVersion => _host.BindingsVersion;

    /// <inheritdoc />
    public string ImportName => _host.ImportName;

    /// <inheritdoc />
    public int EventCount { get; private set; }

    /// <inheritdoc />
    public HostEventInfo? LastEvent { get; private set; }

    /// <inheritdoc />
    public void TakeProgramLines(Action<HostLogEntry> receiver, bool withRuntime = false)
    {
        ArgumentNullException.ThrowIfNull(receiver);
        if (Interlocked.CompareExchange(ref _programLines, new ProgramLines(receiver, withRuntime), null) is not null)
        {
            throw new InvalidOperationException("The programs' lines already have a receiver.");
        }
    }

    /// <inheritdoc />
    public MemoryBudget GetMemoryBudget() => _host.GetMemoryBudget();

    /// <inheritdoc />
    public MemoryStatus GetMemoryStatus() => _host.GetMemoryStatus();

    /// <inheritdoc />
    public JitStatus GetJitStatus() => _host.GetJitStatus();

    /// <inheritdoc />
    public void SetJitEnablerOpened(bool opened) => _host.SetJitEnablerOpened(opened);

    /// <inheritdoc />
    public void NoteJitForeground() => _host.NoteJitForeground();

    /// <inheritdoc />
    public void RequestJitPool(uint sizeMiB) => _host.RequestJitPool(sizeMiB);

    /// <summary>
    /// Sets the host's handlers: failures and log lines go to the log, events to the UI thread.
    /// Main thread only, after the host started.
    /// </summary>
    internal void Attach()
    {
        _host.SetCallbackFailureHandler(exception =>
            _log.Write(LogLevel.Error, LogSource, $"A host callback failed with {exception.GetType().Name}."));
        _host.SetLogHandler(line =>
        {
            // First of all, so that such a line reaches neither the log nor the queue.
            if (Volatile.Read(ref _programLines) is { } taken
                && (line.Source is HostLineSource.GuestOutput or HostLineSource.GuestErrors
                    || (line.Source == HostLineSource.Runtime && taken.WithRuntime)))
            {
                taken.Receiver(line);
                return;
            }

            // A session's record holds a program's lines. The log outlives the session, and the export of
            // another game's session takes lines from it.
            if (!line.IsFromProgram)
            {
                _log.Write(line.Level, LogSource, line.Text);
            }
            else if (_logCaptured)
            {
                _log.Write(line.Level, ProgramLogSource, line.Text);
            }

            _feed.AddLine(line);
        });
        _host.SetEventHandler(_feed.AddEvent);
    }

    // Runs on the UI thread, through the feed.
    private void DeliverLines(IReadOnlyList<HostLogEntry> lines) => LinesReceived?.Invoke(this, lines);

    private void Deliver(HostEventInfo hostEvent)
    {
        EventCount++;
        LastEvent = hostEvent;
        EventReceived?.Invoke(this, hostEvent);
    }

    // Who has the programs' lines, and whether the runtime's go there too.
    private sealed record ProgramLines(Action<HostLogEntry> Receiver, bool WithRuntime);
}
