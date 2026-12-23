// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using ObjCRuntime;
using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.Memory;
using Paneport.Interop;

namespace Paneport.IOS;

// The host's calls through Paneport.Interop, as Paneport.Core's INativeHost: the bindings of
// C-0005, with their records mapped to Paneport.Core's and a HostException turned into a
// NativeHostException, which carries the status and the host's own fixed message. A function that
// a later minor version added goes through HostExports, so that a host that predates it fails the
// call with the status Unsupported instead of an EntryPointNotFoundException.
internal sealed class InteropNativeHost : INativeHost
{
    // Where the app's bundle holds the host (C-0009 section 4).
    private const string BundledHost = "Frameworks/paneport_host.framework/paneport_host";

    // RTLD_LAZY and RTLD_NOLOAD: a handle only for a library that the process loaded already.
    private const int LoadedOnly = 0x1 | 0x10;

    // How the app imports the host and, once it is loaded, whether it came from the app's bundle. The
    // path is relative to the bundle, because the bundle's own path names the installation.
    public string ImportName => $"Framework: {NativeHost.LibraryName}, {LoadedFrom()}";

    private static string LoadedFrom()
    {
        var handle = Dlfcn.dlopen(Path.Combine(NSBundle.MainBundle.BundlePath, BundledHost), LoadedOnly);
        if (handle == IntPtr.Zero)
        {
            return $"not loaded from {BundledHost}";
        }

        _ = Dlfcn.dlclose(handle);
        return $"loaded from {BundledHost}";
    }

    public HostAbiVersion BindingsVersion { get; } = new(HostAbi.Major, HostAbi.Minor);

    public HostAbiVersion ReadAbiVersion() => HostAbiVersion.FromPacked(NativeHost.ReadAbiVersion());

    public void Initialize(string crashRecordFolder) => Call(() => NativeHost.Initialize(crashRecordFolder));

    // HostProgramKind has the values of Paneport.Core's ProgramRole (interop.md section 4).
    public void SetEventHandler(Action<HostEventInfo>? handler) => Call(() => NativeHost.SetEventHandler(
        handler is null ? null : hostEvent => handler(new HostEventInfo(
            hostEvent.Kind,
            hostEvent.Code,
            hostEvent.Handle,
            hostEvent.Address,
            hostEvent.Parent,
            hostEvent.LeftBehind,
            (ProgramRole)(int)hostEvent.Role))));

    // HostLogLevel has the values of Paneport.Core's LogLevel (interop.md section 4).
    public void SetLogHandler(Action<HostLogEntry>? handler) => Call(() => NativeHost.SetLogHandler(
        handler is null ? null : line => handler(new HostLogEntry(
            (LogLevel)(int)line.Level,
            line.ThreadId,
            line.Text,
            (HostLineSource)(int)line.Source,
            line.Process,
            line.IsContinuation,
            line.DroppedLines))));

    public void SetCallbackFailureHandler(Action<Exception>? handler) => NativeHost.SetCallbackFailureHandler(handler);

    public MemoryBudget GetMemoryBudget()
    {
        var budget = Call(NativeHost.GetMemoryBudget);
        return new MemoryBudget(budget.LimitBytes, budget.AvailableBytes, budget.FootprintBytes, budget.GameModeLevelReached);
    }

    // HostMemoryPressure and HostThermalState have the values of Paneport.Core's enums.
    public MemoryStatus GetMemoryStatus()
    {
        var status = HostExports.Call(MemoryStatus.AddedIn, () => Call(NativeHost.GetMemoryStatus));
        return new MemoryStatus(
            new MemoryBudget(status.LimitBytes, status.AvailableBytes, status.FootprintBytes, status.GameModeLevelReached),
            status.PeakFootprintBytes,
            status.HighestLimitBytes,
            status.JitPoolBytes,
            status.PhysicalMemoryBytes,
            (MemoryPressure)(int)status.Pressure,
            (ThermalState)(int)status.Thermal);
    }

    public string ReadDeviceModel() => HostExports.Call(DeviceModel.AddedIn, () => Call(NativeHost.ReadDeviceModel));

    // The JIT group is in interface 1.3 (JitStatus.AddedIn). Its enums have the values of Paneport.Core's
    // (jit.md section 8), and the status's members are the same, in the same order.
    public JitStatus GetJitStatus()
    {
        var status = HostExports.Call(JitStatus.AddedIn, () => Call(NativeHost.GetJitStatus));
        return new JitStatus(
            (JitState)(int)status.State,
            (JitFailure)(int)status.Failure,
            status.DebuggedSinceLaunch,
            status.AttachedNow,
            status.EnablerOpened,
            status.ForeignDebugger,
            status.RequestedMiB,
            status.PoolMiB,
            status.RegionsPlanned,
            status.RegionsMapped,
            status.InStateMilliseconds,
            status.DebuggerAttachedMilliseconds,
            status.RequestingMilliseconds,
            status.WaitingDetachMilliseconds,
            status.VerifyingMilliseconds,
            status.AuthorizationMilliseconds);
    }

    public void SetJitEnablerOpened(bool opened) =>
        HostExports.Call(JitStatus.AddedIn, () => Call(() => NativeHost.SetJitEnablerOpened(opened)));

    public void NoteJitForeground() => HostExports.Call(JitStatus.AddedIn, () => Call(NativeHost.NoteJitForeground));

    public void RequestJitPool(uint sizeMiB) =>
        HostExports.Call(JitStatus.AddedIn, () => Call(() => NativeHost.RequestJitPool(sizeMiB)));

    private static void Call(Action call)
    {
        try
        {
            call();
        }
        catch (HostException exception)
        {
            throw new NativeHostException(exception.Status.ToString(), exception.Message, exception);
        }
    }

    private static T Call<T>(Func<T> call)
    {
        try
        {
            return call();
        }
        catch (HostException exception)
        {
            throw new NativeHostException(exception.Status.ToString(), exception.Message, exception);
        }
    }
}
