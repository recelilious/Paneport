// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Memory;

namespace Paneport.Tests.Fakes;

// The host's calls as Paneport.Interop offers them, recorded in order. A test sets the version
// the host reports and can make a call fail; it reaches the handlers that the adapter set, to
// send an event or a log line from any thread as the host event thread does.
internal sealed class FakeNativeHost : INativeHost
{
    private readonly List<string> _calls = [];

    public string ImportName { get; init; } = "Framework";

    public HostAbiVersion BindingsVersion { get; init; } = new(1, 1);

    public HostAbiVersion Version { get; set; } = new(1, 1);

    public Exception? ReadVersionFailure { get; set; }

    public Exception? InitializeFailure { get; set; }

    public string? CrashRecordFolder { get; private set; }

    public Action<HostEventInfo>? EventHandler { get; private set; }

    public Action<HostLogEntry>? LogHandler { get; private set; }

    public Action<Exception>? FailureHandler { get; private set; }

    public MemoryBudget Budget { get; set; }

    public string Model { get; set; } = "iPhone18,1";

    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_calls)
            {
                return [.. _calls];
            }
        }
    }

    public HostAbiVersion ReadAbiVersion()
    {
        Record(nameof(ReadAbiVersion));
        return ReadVersionFailure is { } failure ? throw failure : Version;
    }

    public void Initialize(string crashRecordFolder)
    {
        Record(nameof(Initialize));
        if (InitializeFailure is { } failure)
        {
            throw failure;
        }

        CrashRecordFolder = crashRecordFolder;
    }

    public void SetEventHandler(Action<HostEventInfo>? handler)
    {
        Record(nameof(SetEventHandler));
        EventHandler = handler;
    }

    public void SetLogHandler(Action<HostLogEntry>? handler)
    {
        Record(nameof(SetLogHandler));
        LogHandler = handler;
    }

    public void SetCallbackFailureHandler(Action<Exception>? handler)
    {
        Record(nameof(SetCallbackFailureHandler));
        FailureHandler = handler;
    }

    public MemoryBudget GetMemoryBudget() => Budget;

    public MemoryStatus MemoryStatus { get; set; }

    // pp_memory_get_status is in interface 1.10, which an older host lacks.
    public MemoryStatus GetMemoryStatus() => HostExports.Call(
        MemoryStatus.AddedIn,
        () => Version.Minor >= MemoryStatus.AddedIn.Minor ? MemoryStatus : throw new EntryPointNotFoundException("pp_memory_get_status"));

    // A host older than the version that added pp_device_get_model lacks the function, so the
    // bindings' call throws EntryPointNotFoundException, which the adapter guards as the iOS
    // head's does.
    public string ReadDeviceModel() => HostExports.Call(
        DeviceModel.AddedIn,
        () => Version.Minor >= DeviceModel.AddedIn.Minor ? Model : throw new EntryPointNotFoundException("pp_device_get_model"));

    // The JIT group is in interface 1.3, so an older host lacks these functions and the bindings'
    // call throws EntryPointNotFoundException, which HostExports turns into a NativeHostException.
    public JitStatus JitStatus { get; set; }

    public JitStatus GetJitStatus() => HostExports.Call(JitStatus.AddedIn, () => JitGroup(nameof(GetJitStatus), () => JitStatus));

    public void SetJitEnablerOpened(bool opened) =>
        HostExports.Call(JitStatus.AddedIn, () => JitGroup($"{nameof(SetJitEnablerOpened)}({opened})", () => true));

    public void NoteJitForeground() =>
        HostExports.Call(JitStatus.AddedIn, () => JitGroup(nameof(NoteJitForeground), () => true));

    public void RequestJitPool(uint sizeMiB) =>
        HostExports.Call(JitStatus.AddedIn, () => JitGroup($"{nameof(RequestJitPool)}({sizeMiB})", () => true));

    private T JitGroup<T>(string call, Func<T> result)
    {
        if (Version.Minor < JitStatus.AddedIn.Minor)
        {
            throw new EntryPointNotFoundException(call);
        }

        Record(call);
        return result();
    }

    private void Record(string call)
    {
        lock (_calls)
        {
            _calls.Add(call);
        }
    }
}
