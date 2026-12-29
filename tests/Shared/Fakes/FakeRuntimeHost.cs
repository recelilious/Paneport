// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Memory;

namespace Paneport.Tests.Fakes;

// A runtime host whose values a test sets. It counts how often the budget is read, and a test can
// raise an event as the adapter does on the UI thread.
internal sealed class FakeRuntimeHost : IRuntimeHost
{
    public const ulong BytesPerMegabyte = 1024 * 1024;

    private readonly List<string> _jitCalls = [];

    public event EventHandler<HostEventInfo>? EventReceived;

    public event EventHandler<IReadOnlyList<HostLogEntry>>? LinesReceived;

    // Who gets the programs' lines instead of LinesReceived; null until someone took them.
    public Action<HostLogEntry>? ProgramLines { get; private set; }

    public void TakeProgramLines(Action<HostLogEntry> receiver, bool withRuntime = false)
    {
        ProgramLines = ProgramLines is null ? receiver : throw new InvalidOperationException("The lines already have a receiver.");
        TakesRuntimeLines = withRuntime;
    }

    public bool TakesRuntimeLines { get; private set; }

    public string ImplementationName { get; init; } = "Fake host for tests";

    public HostAbiVersion AbiVersion { get; init; } = new(1, 1);

    public HostAbiVersion BindingsVersion { get; init; } = new(1, 1);

    public string ImportName { get; init; } = "Fake import for tests";

    public int EventCount { get; private set; }

    public HostEventInfo? LastEvent { get; private set; }

    public MemoryBudget Budget { get; set; } = new(
        limitBytes: 6_144 * BytesPerMegabyte,
        availableBytes: 5_120 * BytesPerMegabyte,
        footprintBytes: 1_024 * BytesPerMegabyte,
        gameModeLevelReached: false);

    public int BudgetReads { get; private set; }

    public bool FailReads { get; set; }

    public MemoryBudget GetMemoryBudget()
    {
        BudgetReads++;
        return FailReads ? throw new NativeHostException("SystemFailure", "The test fails the read.", null) : Budget;
    }

    // What GetMemoryStatus adds to Budget; a test sets it as the host's governor would.
    public MemoryPressure Pressure { get; set; }

    public ThermalState Thermal { get; set; }

    public ulong JitPoolBytes { get; set; }

    public int StatusReads { get; private set; }

    // Called before each status read, so that a test can move the budget between reads.
    public Action<int>? BeforeStatusRead { get; set; }

    public MemoryStatus GetMemoryStatus()
    {
        StatusReads++;
        BeforeStatusRead?.Invoke(StatusReads);
        return FailReads
            ? throw new NativeHostException("SystemFailure", "The test fails the read.", null)
            : new MemoryStatus(Budget, Budget.FootprintBytes, Budget.LimitBytes, JitPoolBytes, 0, Pressure, Thermal);
    }

    // The JIT status that GetJitStatus returns; a test sets it as the host's state moves.
    public JitStatus JitStatus { get; set; }

    // When set, NoteJitForeground puts it into JitStatus, as the host reads the debugger flags.
    public JitStatus? JitStatusOnForeground { get; set; }

    // Makes GetJitStatus fail as a host older than interface 1.3 does.
    public bool JitUnreadable { get; set; }

    // Makes every JIT call fail, as the host does when its state does not take the call; null for none.
    public NativeHostException? JitCallFailure { get; set; }

    // Decides for each JIT call, by its text, whether it fails; it may also move the host's state, as
    // a call that races with the host's own thread would see it. Null fails by JitCallFailure alone.
    public Func<string, NativeHostException?>? JitCallFailureFor { get; set; }

    public int JitReads { get; private set; }

    // The JIT calls in order, such as "SetJitEnablerOpened(True)", "NoteJitForeground" and
    // "RequestJitPool(512)". FakeUrlOpener adds "OpenAsync", so that a test can check the order.
    public IReadOnlyList<string> JitCalls => _jitCalls;

    public JitStatus GetJitStatus()
    {
        JitReads++;
        return JitUnreadable ? throw new NativeHostException("Unsupported", "The test host has no JIT group.", null) : JitStatus;
    }

    public void SetJitEnablerOpened(bool opened) => RecordJitCall($"SetJitEnablerOpened({opened})");

    public void NoteJitForeground()
    {
        RecordJitCall(nameof(NoteJitForeground));
        JitStatus = JitStatusOnForeground ?? JitStatus;
    }

    public void RequestJitPool(uint sizeMiB) => RecordJitCall($"RequestJitPool({sizeMiB})");

    // Records a call that did not come through the host, in the order of the others.
    public void Record(string call) => _jitCalls.Add(call);

    // Raises a batch of lines, as the adapter does on the UI thread.
    public void RaiseLines(params HostLogEntry[] lines) => LinesReceived?.Invoke(this, lines);

    public void Raise(HostEventInfo hostEvent)
    {
        EventCount++;
        LastEvent = hostEvent;
        EventReceived?.Invoke(this, hostEvent);
    }

    private void RecordJitCall(string call)
    {
        _jitCalls.Add(call);
        if ((JitCallFailureFor?.Invoke(call) ?? JitCallFailure) is { } failure)
        {
            throw failure;
        }
    }
}
