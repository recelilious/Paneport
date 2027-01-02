// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Net;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Memory;
using Paneport.Core.Receiving;
using Paneport.Core.Sessions;
using Paneport.IOS;

namespace Paneport.DeviceTest.NativePages;

// The phone as the samples have it. The preparation, a game and its end go as the walk and the pictures say, and the
// time can be put forward. Nothing real opens, runs or closes. What it measures is the running app's.
internal sealed class SamplePhone(IRuntimeHost running)
    : TimeProvider, IRuntimeHost, IUrlOpener, IAppExit, ILocalAddressSource
{
    // The program that SampleRuntime starts.
    public const ulong Program = 7;

    private JitStatus _jit;
    private int _parts;
    private TimeSpan _skipped;

    public event EventHandler<HostEventInfo>? EventReceived;

    public event EventHandler<IReadOnlyList<HostLogEntry>>? LinesReceived
    {
        add
        {
        }

        remove
        {
        }
    }

    // What a game of the samples would make of the phone, where a picture shows numbers.
    public MemoryStatus? Memory { get; set; }

    public FrameLimit Limit { get; set; }

    // Holds a started game back until it is set, where a picture shows the start.
    public TaskCompletionSource? Starting { get; set; }

    // Where the input of the sample game ends.
    public SampleInput? Input { get; set; }

    // What the app's screen of a game threw as it was to come.
    public Exception? Failure { get; set; }

    // The control presets of the player's own, of which the walk shares one with all programs.
    public ControlPresetStore? Presets { get; set; }

    // Where a computer reaches it, which is the Mac itself, or null without a Wi-Fi.
    public LocalAddress? Address { get; set; } = new(IPAddress.Loopback, 8);

    LocalAddress? ILocalAddressSource.Current => Address;

    public long FreeBytes { get; set; } = 64_000_000_000;

    // Its app's way to the background and back.
    public AppLifecycle Lifecycle { get; } = new();

    // After so many parts of files a work on them waits, where a picture shows it; null lets it run.
    public int? PartsUntilTheWorkWaits { get; set; }

    // Whether the helper app opens, and how often it was asked for.
    public bool HasTheHelper { get; set; } = true;

    public int Openings { get; private set; }

    // How often the app was asked to end.
    public int Closings { get; private set; }

    public string ImplementationName => running.ImplementationName;

    public HostAbiVersion AbiVersion => running.AbiVersion;

    public HostAbiVersion BindingsVersion => running.BindingsVersion;

    public string ImportName => running.ImportName;

    public int EventCount => 0;

    public HostEventInfo? LastEvent => null;

    // The file manager asks this before each part of a file. No game runs, and a work that waited ends with a yes.
    public bool WaitsOrRuns()
    {
        if (PartsUntilTheWorkWaits is not { } parts || ++_parts < parts)
        {
            return false;
        }

        Thread.Sleep(TimeSpan.FromSeconds(30));
        return true;
    }

    public void GoTo(JitState state)
    {
        var pool = state == JitState.Ready ? JitPool.DefaultMiB : 0;
        _jit = _jit with { State = state, RequestedMiB = pool, PoolMiB = pool };
        EventReceived?.Invoke(this, new HostEventInfo(JitPool.StateChangedEvent, (long)state, 0, 0));
    }

    // iOS tells of a change once, and the readings after it keep the state (MemoryWatch).
    public void Heat(ThermalState state) =>
        EventReceived?.Invoke(this, new HostEventInfo(MemoryEvents.ThermalStateChanged, (long)state, 0, 0));

    public void EndTheGame(long code) =>
        EventReceived?.Invoke(this, new HostEventInfo(SessionEvents.ProcessExited, code, Program, 0));

    public void Skip(TimeSpan time) => _skipped += time;

    public override long GetTimestamp() =>
        base.GetTimestamp() + (long)(_skipped.TotalSeconds * TimestampFrequency);

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + _skipped;

    public Task<bool> OpenAsync(string url)
    {
        Openings++;
        return Task.FromResult(HasTheHelper);
    }

    public void EndApp() => Closings++;

    public void TakeProgramLines(Action<HostLogEntry> receiver, bool withRuntime = false)
    {
    }

    public MemoryBudget GetMemoryBudget() => Memory?.Budget ?? running.GetMemoryBudget();

    public MemoryStatus GetMemoryStatus() => Memory ?? running.GetMemoryStatus();

    public JitStatus GetJitStatus() => _jit;

    public void SetJitEnablerOpened(bool opened)
    {
    }

    public void NoteJitForeground()
    {
    }

    public void RequestJitPool(uint sizeMiB)
    {
    }
}
