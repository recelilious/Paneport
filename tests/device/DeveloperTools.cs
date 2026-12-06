// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Security.Cryptography;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Interop;
using Paneport.IOS;

namespace Paneport.DeviceTest;

// The first pages of the developer menu (M1.3, S1.3.10), which L1 steps 13 to 15 use on the
// device: the interface conformance test of C-0005 section 5, a test item in the keychain, and a
// test crash record through the host's test export.
internal static class DeveloperTools
{
    // The key of the token store page's item, which is never the sign-in's (SecureTokenStore.ItemKey).
    public const string TestItemKey = "developer-test-item";

    private const int TestItemLength = 32;

    // What the memory page's canary writes through the memory tier: 512 MiB, the L6 brief's size.
    private const ulong TierCanaryBytes = 512UL * Mebibyte;

    private const ulong Mebibyte = 1024 * 1024;

    private static readonly TimeSpan s_mapLimit = TimeSpan.FromSeconds(10);

    // The class that tests/Paneport.Interop.Tests runs on macOS, here against the framework of the
    // ios-device-test build.
    public static DeveloperToolViewModel InterfaceConformance(ILog log) => new(
        "Interface conformance",
        "Compares the size and every member offset of each struct of the host interface between the host and Paneport.Interop.",
        [
            new DeveloperAction("Run", _ =>
            {
                var problems = LayoutConformance.Check();
                var structs = HostTestExports.ReadLayoutTable().Count;
                return Task.FromResult(problems.Count == 0
                    ? string.Create(CultureInfo.InvariantCulture, $"PASS: every struct size and member offset matches ({structs} structs).")
                    : "FAIL:\n" + string.Join('\n', problems));
            }),
        ],
        log);

    public static DeveloperToolViewModel TokenStore(KeychainItemStore keychain, ILog log)
    {
        byte[]? written = null;
        return new DeveloperToolViewModel(
            "Token store",
            "Writes a test item of random bytes to the keychain, reads it back with its attributes, and deletes it. The sign-in's own item is never touched.",
            [
                new DeveloperAction("Write test item", async cancellationToken =>
                {
                    written = RandomNumberGenerator.GetBytes(TestItemLength);
                    await keychain.WriteAsync(TestItemKey, written, cancellationToken);
                    return string.Create(CultureInfo.InvariantCulture, $"Written: {written.Length} bytes.");
                }),
                new DeveloperAction("Read", async cancellationToken =>
                {
                    var bytes = await keychain.ReadAsync(TestItemKey, cancellationToken);
                    if (bytes is null || KeychainItemStore.ReadAttributes(TestItemKey) is not { } attributes)
                    {
                        return "No item.";
                    }

                    var match = written is not null && bytes.AsSpan().SequenceEqual(written)
                        ? "match"
                        : "no match: the item was not written in this run";
                    var accessible = attributes.AfterFirstUnlockThisDeviceOnly
                        ? "accessible after first unlock, this device only"
                        : "accessible otherwise than after first unlock, this device only";
                    var synchronizable = attributes.Synchronizable ? "synchronizable" : "not synchronizable";
                    return string.Create(CultureInfo.InvariantCulture, $"{match}, {bytes.Length} bytes; {accessible}; {synchronizable}.");
                }),
                new DeveloperAction("Delete", async cancellationToken =>
                {
                    await keychain.DeleteAsync(TestItemKey, cancellationToken);
                    written = null;
                    return "Deleted.";
                }),
            ],
            log);
    }

    public static DeveloperToolViewModel CrashRecord(ILog log) => new(
        "Crash record",
        "Writes a crash record marked as a test, through the writer that a fatal fault uses. Close the app in the app switcher and reopen it: Diagnostics then shows the record.",
        [
            new DeveloperAction("Write test record", _ =>
            {
                HostTestExports.WriteTestCrashRecord("Test record from the developer menu");
                return Task.FromResult("Written. Close the app in the app switcher, reopen it and open Diagnostics.");
            }),
        ],
        log);

    // The previous run's crash record message and the end of its managed log (L4): the text is made when the page opens and
    // again at each Refresh, and goes through the redactor.
    public static DeveloperToolViewModel PreviousRun(string cachesFolder, string logsFolder, PersonalDataRedactor redactor, ILog log) => new(
        "Previous run",
        "Shows the message of the previous run's crash record and the last 40 lines of the previous run's log. The crash record stays until Diagnostics dismisses it.",
        [
            new DeveloperAction("Refresh", _ => Task.FromResult(PreviousRunText.Build(cachesFolder, logsFolder, redactor))),
        ],
        log,
        PreviousRunText.Build(cachesFolder, logsFolder, redactor));

    // The probes P1 to P3 of M4.4 (docs/design/runtime-ios.md section 5.4) and the print of the
    // address map, for the L4 evidence record. A probe changes the JIT code pool for good, so the
    // launch that runs one starts no session afterwards.
    public static DeveloperToolViewModel JitLayout(IRuntimeHost host, ILog log) => new(
        "JIT pool layout",
        "Tries the three ways to hold the native code of PE images in the JIT code pool, on the pool's last region, and logs the address map. The pool must be ready. A probe changes the pool for good: relaunch the app before a session.",
        [
            new DeveloperAction("P1: replace a range", _ => Task.FromResult(RunLayoutProbe(1))),
            new DeveloperAction("P2: map a page twice", _ => Task.FromResult(RunLayoutProbe(2))),
            new DeveloperAction("P3: writable and back", _ => Task.FromResult(RunLayoutProbe(3))),
            new DeveloperAction("Log the address map", cancellationToken => LogAddressMapAsync(host, cancellationToken)),
        ],
        log);

    // The walk's lines come back through the host's log, and the page shows the two that the evidence
    // asks for. The walk runs off the UI thread, where the host waits for room in its log queue; a line
    // that the feed dropped never comes, hence the limit.
    private static async Task<string> LogAddressMapAsync(IRuntimeHost host, CancellationToken cancellationToken)
    {
        var map = new AddressMapLines();
        var complete = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<IReadOnlyList<HostLogEntry>> follow = (_, lines) =>
        {
            foreach (var line in lines)
            {
                map.Add(line.Text);
            }

            if (map.Complete)
            {
                complete.TrySetResult();
            }
        };

        host.LinesReceived += follow;
        try
        {
            var (freeBytes, otherExecutablePages) = await Task.Run(() => HostTestExports.LogAddressMap(0), cancellationToken);
            await Task.WhenAny(complete.Task, Task.Delay(s_mapLimit, cancellationToken));
            return string.Create(
                CultureInfo.InvariantCulture,
                $"Logged. {freeBytes / (1024 * 1024)} MiB of addresses are free; {otherExecutablePages} executable pages lie outside the pool and the system's images.\n{map.Describe()}");
        }
        finally
        {
            host.LinesReceived -= follow;
        }
    }

    private static string RunLayoutProbe(uint probe)
    {
        var (outcome, detail) = HostTestExports.RunJitLayoutProbe(probe);
        return outcome switch
        {
            0 => string.Create(CultureInfo.InvariantCulture, $"PASS: probe {probe} ran its routine."),
            1 => string.Create(CultureInfo.InvariantCulture, $"REFUSED: the system refused a step of probe {probe} ({detail})."),
            2 => string.Create(CultureInfo.InvariantCulture, $"FAULT: a routine of probe {probe} faulted with signal {detail}."),
            _ => string.Create(CultureInfo.InvariantCulture, $"WRONG VALUE: a routine of probe {probe} returned {detail}."),
        };
    }

    // The memory page of M6.3 (docs/design/memory.md sections 2 and 9): what the governor reads
    // now, and the canary of the memory tier, which writes 512 MiB through the tier's file and
    // reports how much the footprint grew. The tier is meant to keep that growth small, which is
    // not yet verified on device; the page's verdict is what decides whether the tier may be
    // turned on. The canary needs no session and must not run beside one.
    public static DeveloperToolViewModel Memory(IRuntimeHost host, string cachesFolder, ILog log) => new(
        "Memory",
        "Shows the memory limit, the footprint, its peak, the Game Mode flag and the thermal state, and runs the memory tier's canary: 512 MiB written through the tier, read back and given back, with the footprint before, filled and after. Not yet verified on device: the canary passes when the footprint grows by less than an eighth of what was written. Run it with no session running.",
        [
            new DeveloperAction("Read the memory status", _ => Task.FromResult(DescribeMemory(host.GetMemoryStatus()))),
            new DeveloperAction("Run the tier canary", async cancellationToken =>
            {
                var folder = Path.Combine(cachesFolder, "tier-canary");
                Directory.CreateDirectory(folder);
                var result = await Task.Run(() => HostTestExports.RunMemoryTierCanary(folder, TierCanaryBytes), cancellationToken);
                return DescribeCanary(result);
            }),
        ],
        log);

    private static string DescribeMemory(MemoryStatus status) => string.Create(
        CultureInfo.InvariantCulture,
        $"Limit {Mib(status.Budget.LimitBytes)} MiB, available {Mib(status.Budget.AvailableBytes)} MiB, footprint {Mib(status.Budget.FootprintBytes)} MiB, peak {Mib(status.PeakFootprintBytes)} MiB, highest limit {Mib(status.HighestLimitBytes)} MiB.\nGame Mode level: {(status.Budget.GameModeLevelReached ? "reached" : "not reached")}. Thermal state: {status.Thermal}. Pressure: {status.Pressure}.\nJIT pool {Mib(status.JitPoolBytes)} MiB; physical memory reported to Windows {Mib(status.PhysicalMemoryBytes)} MiB.");

    private static string DescribeCanary(TierCanaryResult result) => string.Create(
        CultureInfo.InvariantCulture,
        $"{(result.Passed ? "PASS" : "FAIL")}: {Mib(result.Bytes)} MiB in {result.Commits} commits; the footprint grew by {Mib(result.FootprintGrowthBytes)} MiB (from {Mib(result.FootprintBeforeBytes)} to {Mib(result.FootprintFilledBytes)}, {Mib(result.FootprintAfterBytes)} after); the file took {Mib(result.AllocatedBytes)} MiB; {result.MismatchedPages} pages did not read back; {Mib(result.MappedAfterBytes)} MiB stayed in the tier. Not yet verified on device.");

    private static ulong Mib(ulong bytes) => bytes / Mebibyte;

    // The self-test of the JIT code pool (docs/design/jit.md section 7.1): the host writes a small
    // routine of its own into the first page of every region, runs it from the executable view and
    // wipes it. A fault is reported, never fatal. Without a ready pool, as in the iOS simulator, the
    // host refuses and the page says so in plain words.
    public static DeveloperToolViewModel JitSelfTest(ILog log) => new(
        "JIT self-test",
        "Runs a small routine of the host's own from the first page of each region of the JIT code pool, after checking the protections of both views of the page. The pool must be ready: enable JIT first. The routine is wiped afterwards, and the test can run again.",
        [
            new DeveloperAction("Run the self-test", _ => Task.FromResult(RunSelfTest())),
        ],
        log);

    private static string RunSelfTest()
    {
        try
        {
            var (outcome, detail, regions) = HostTestExports.RunJitSelfTest();
            return outcome switch
            {
                0 => string.Create(CultureInfo.InvariantCulture, $"PASS: the routine ran in {regions} regions."),
                1 => string.Create(CultureInfo.InvariantCulture, $"FAULT: the routine faulted with signal {detail} after {regions} regions passed."),
                2 => string.Create(CultureInfo.InvariantCulture, $"WRONG VALUE: the routine returned {detail} after {regions} regions passed."),
                _ => string.Create(CultureInfo.InvariantCulture, $"PROTECTION: a view or the alias of region {detail} did not have the protection that it needs; {regions} regions passed before it."),
            };
        }
        catch (HostException exception) when (exception.Status == HostStatus.JitNotReady)
        {
            return "Not run: the JIT code pool is not ready. Open JIT setup and enable JIT first.";
        }
        catch (HostException exception) when (exception.Status == HostStatus.Busy)
        {
            return "Not run: a session is running and uses the pool.";
        }
    }
}
