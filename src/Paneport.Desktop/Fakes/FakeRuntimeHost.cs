// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Memory;

namespace Paneport.Desktop.Fakes;

// Stands in for the native host, which exists only on the device. The values are the ones that
// docs/design/app-shell.md lists: the memory limit that C-0009 section 4 cites without Game Mode,
// and a footprint and available memory that add up to it, as the host's estimate does. It reports
// the interface version of the native host's headers, and sends no event and no line.
internal sealed class FakeRuntimeHost : IRuntimeHost
{
    private const ulong BytesPerMegabyte = 1024 * 1024;

    public event EventHandler<HostEventInfo>? EventReceived
    {
        add { }
        remove { }
    }

    public event EventHandler<IReadOnlyList<HostLogEntry>>? LinesReceived
    {
        add { }
        remove { }
    }

    // No program runs here, so none writes a line.
    public void TakeProgramLines(Action<HostLogEntry> receiver, bool withRuntime = false)
    {
    }

    public string ImplementationName => "Fake host (desktop head sample values, not a device reading)";

    public HostAbiVersion AbiVersion { get; } = new(1, 1);

    public HostAbiVersion BindingsVersion { get; } = new(1, 1);

    public string ImportName => "None: the desktop head loads no native host";

    public int EventCount => 0;

    public HostEventInfo? LastEvent => null;

    // The desktop head has no JIT: it loads no native host, and no debugger or StikDebug exists on
    // the desktop. The status cannot be read, which the JIT setup screen says, and the calls that
    // change the host's state fail as a host without the JIT group would.
    public JitStatus GetJitStatus() => throw NoJit();

    public void SetJitEnablerOpened(bool opened) => throw NoJit();

    public void NoteJitForeground() => throw NoJit();

    public void RequestJitPool(uint sizeMiB) => throw NoJit();

    private static NativeHostException NoJit() =>
        new(HostExports.UnsupportedStatus, "The desktop head has no JIT.", null);

    public MemoryBudget GetMemoryBudget() => new(
        limitBytes: 6_144 * BytesPerMegabyte,
        availableBytes: 5_632 * BytesPerMegabyte,
        footprintBytes: 512 * BytesPerMegabyte,
        gameModeLevelReached: false);

    public MemoryStatus GetMemoryStatus()
    {
        var budget = GetMemoryBudget();
        return new MemoryStatus(
            budget,
            PeakFootprintBytes: budget.FootprintBytes,
            HighestLimitBytes: budget.LimitBytes,
            JitPoolBytes: 0,
            PhysicalMemoryBytes: 0,
            MemoryPressure.Normal,
            ThermalState.Nominal);
    }
}
