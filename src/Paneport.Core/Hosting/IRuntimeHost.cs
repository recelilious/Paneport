// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Jit;
using Paneport.Core.Memory;

namespace Paneport.Core.Hosting;

/// <summary>
/// The native runtime host as the app sees it. View models reach the host only through this
/// interface (C-0004 section 1).
/// </summary>
/// <remarks>
/// For now it covers what the Diagnostics page shows. On the device <see cref="NativeRuntimeHost"/>
/// implements it over Paneport.Interop; the desktop head implements it with a fake.
/// </remarks>
public interface IRuntimeHost
{
    /// <summary>
    /// Raised on the UI thread for each event of the host, in the order the host sent them
    /// (C-0005 section 2).
    /// </summary>
    event EventHandler<HostEventInfo>? EventReceived;

    /// <summary>
    /// Raised on the UI thread with batches of the host's log lines, in the order the host sent them,
    /// and in order with <see cref="EventReceived"/>: every line that the host delivered before an
    /// event is raised before it, and the lines after it come after it. A report that lines were
    /// dropped (<see cref="HostLogEntry.DroppedLines"/>) stands where the gap is.
    /// </summary>
    event EventHandler<IReadOnlyList<HostLogEntry>>? LinesReceived;

    /// <summary>
    /// Gets the name of the implementation, such as a fake or the native host, so that a fake
    /// value is never mistaken for a device reading.
    /// </summary>
    string ImplementationName { get; }

    /// <summary>Gets the version of the host interface that the host implements (<c>pp_abi_version</c>).</summary>
    HostAbiVersion AbiVersion { get; }

    /// <summary>
    /// Gets the version that the app's bindings were written against. The host is compatible
    /// when the major versions match (C-0005 section 1).
    /// </summary>
    HostAbiVersion BindingsVersion { get; }

    /// <summary>Gets how the app imports the host, such as the framework or <c>__Internal</c> (C-0009 section 4).</summary>
    string ImportName { get; }

    /// <summary>Gets how many events the host sent since the app started. UI thread.</summary>
    int EventCount { get; }

    /// <summary>Gets the last event that the host sent, or null when it sent none. UI thread.</summary>
    HostEventInfo? LastEvent { get; }

    /// <summary>
    /// Hands every line that a Windows program writes from now on to one receiver and to nothing
    /// else: not to <see cref="LinesReceived"/> and not to the log. It holds until the app ends,
    /// and only once, because a launch of the app has one session. The receiver runs on the host's
    /// event thread, must return quickly, and gets each line before the UI thread gets an event
    /// that the host sent after it.
    /// </summary>
    /// <param name="receiver">Gets the lines, their pieces and the reports of dropped ones.</param>
    /// <param name="withRuntime"> Whether every line of the runtime itself goes to the receiver
    /// too, with and without <see cref="HostLogEntry.CapturedPrefix"/>. A session that holds a
    /// sign-in asks for it, since such a line can name a file of the account. </param> <exception
    /// cref="InvalidOperationException">The lines already have a receiver.</exception>
    void TakeProgramLines(Action<HostLogEntry> receiver, bool withRuntime = false);

    /// <summary>Reads the current memory budget (<c>pp_memory_get_budget</c>). Any thread may call it.</summary>
    /// <returns>The memory figures at the time of the call.</returns>
    MemoryBudget GetMemoryBudget();

    /// <summary>
    /// Reads what the host's memory and thermal governor knows (<c>pp_memory_get_status</c>). Any
    /// thread may call it.
    /// </summary>
    /// <returns>The status at the time of the call.</returns>
    /// <exception cref="NativeHostException">The host cannot tell, as one older than interface 1.10.</exception>
    MemoryStatus GetMemoryStatus();

    /// <summary>
    /// Reads the JIT provider's status (<c>pp_jit_get_state</c>). Any thread may call it.
    /// </summary>
    /// <returns>The status at the time of the call.</returns>
    /// <exception cref="NativeHostException">The host cannot tell: it predates interface 1.3, or it is not a device host.</exception>
    JitStatus GetJitStatus();

    /// <summary>
    /// Tells the host that the app is about to open the enabler's URL, or that iOS refused to
    /// (<c>pp_jit_set_enabler_opened</c>, C-0006 section 3 step 2). Main thread only.
    /// </summary>
    /// <param name="opened">True right before the app opens the URL; false when iOS refused to open it.</param>
    /// <exception cref="NativeHostException">The host refused the call.</exception>
    void SetJitEnablerOpened(bool opened);

    /// <summary>
    /// Tells the host that the app returned to the foreground, so that it reads the debugger flags
    /// again (<c>pp_jit_note_foreground</c>). Main thread only.
    /// </summary>
    /// <exception cref="NativeHostException">The host refused the call.</exception>
    void NoteJitForeground();

    /// <summary>
    /// Asks the host for the executable pool (<c>pp_jit_request_pool</c>), which it does after the
    /// <see cref="JitState.DebuggerAttached"/> event. Main thread only.
    /// </summary>
    /// <param name="sizeMiB">The pool size in MiB; <see cref="JitPool.DefaultMiB"/> unless a title says otherwise.</param>
    /// <exception cref="NativeHostException">The state is not <see cref="JitState.DebuggerAttached"/>, or the host refused the call.</exception>
    void RequestJitPool(uint sizeMiB);
}
