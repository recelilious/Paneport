// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Runtime.InteropServices;
using CoreFoundation;
using Foundation;
using Paneport.Core.Hosting;
using Paneport.Core.Memory;
using Paneport.Interop;
using UIKit;

namespace Paneport.DeviceTest;

// The device's side of the memory page's runs. The memory comes from malloc in large blocks, which it maps
// as fresh anonymous memory, and is filled with random bytes: the footprint counts a compressed page like
// any other (docs/design/memory.md section 9), but pages that shrink would leave the system more room than a
// game's data does. Not yet verified on device.
internal sealed class MemoryRunDevice(IRuntimeHost host, string cachesFolder) : IMemoryRunDevice
{
    // What the memory tier's canary writes: 512 MiB, the L6 brief's size.
    private const ulong TierCanaryBytes = 512UL * Mebibyte;
    private const int Mebibyte = 1024 * 1024;
    private const int BlockMebibytes = 64;

    private readonly List<nint> _blocks = [];
    private int _usedOfBlock = BlockMebibytes;
    private byte[]? _content;

    public MemoryStatus ReadStatus() => host.GetMemoryStatus();

    public void WriteMebibyte()
    {
        if (_usedOfBlock == BlockMebibytes)
        {
            _blocks.Add(Marshal.AllocHGlobal(BlockMebibytes * Mebibyte));
            _usedOfBlock = 0;
        }

        _content ??= MakeContent();
        Marshal.Copy(_content, 0, _blocks[^1] + (_usedOfBlock * Mebibyte), Mebibyte);
        _usedOfBlock++;
    }

    public void Free()
    {
        foreach (var block in _blocks)
        {
            Marshal.FreeHGlobal(block);
        }

        _blocks.Clear();
        _usedOfBlock = BlockMebibytes;
    }

    // In whole milliseconds, rounded up: Thread.Sleep drops the rest, and a wait of less than one would spin.
    public void Wait(TimeSpan time) => Thread.Sleep((int)Math.Ceiling(time.TotalMilliseconds));

    public Task<string> RunTierCanaryAsync() => Task.Run(() =>
    {
        var folder = Path.Combine(cachesFolder, "tier-canary");
        Directory.CreateDirectory(folder);
        var result = HostTestExports.RunMemoryTierCanary(folder, TierCanaryBytes);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{(result.Passed ? "PASS" : "FAIL")}: {Mib(result.Bytes)} MiB in {result.Commits} commits; the footprint grew by {Mib(result.FootprintGrowthBytes)} MiB (from {Mib(result.FootprintBeforeBytes)} to {Mib(result.FootprintFilledBytes)}, {Mib(result.FootprintAfterBytes)} after); the file took {Mib(result.AllocatedBytes)} MiB; {result.MismatchedPages} pages did not read back; {Mib(result.MappedAfterBytes)} MiB stayed in the tier.");
    });

    // A second source beside the governor's, which asks for the same reports (governor_platform_ios.m), so
    // the record has the value that iOS sent, before the governor makes a level of it.
    public IDisposable FollowPressure(Action<uint> reported, Action warned)
    {
        var queue = new DispatchQueue("paneport.memory-runs.pressure");
        var source = new DispatchSource.MemoryPressure(
            MemoryPressureFlags.Normal | MemoryPressureFlags.Warn | MemoryPressureFlags.Critical, queue);
        source.SetEventHandler(() => reported((uint)source.PressureFlags));
        source.Resume();
        var observer = NSNotificationCenter.DefaultCenter.AddObserver(
            UIApplication.DidReceiveMemoryWarningNotification, _ => warned());
        return new Following(source, queue, observer);
    }

    private static byte[] MakeContent()
    {
        var content = new byte[Mebibyte];
        new Random(1).NextBytes(content);
        return content;
    }

    private static ulong Mib(ulong bytes) => bytes / Mebibyte;

    private sealed class Following(DispatchSource source, DispatchQueue queue, NSObject observer) : IDisposable
    {
        public void Dispose()
        {
            NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
            source.Cancel();

            // The queue is serial, so a handler that runs has ended before the source goes.
            queue.DispatchSync(() => { });
            source.Dispose();
            queue.Dispose();
        }
    }
}
