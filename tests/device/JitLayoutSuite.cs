// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Logging;
using Paneport.Interop;

namespace Paneport.DeviceTest;

// The JIT layout suite page of L4 (docs/design/runtime-ios.md section 5.4): two launches of the app, each
// prepared before JIT is enabled, then each runs its list of probes on the ready pool. A probe changes the
// pool for good and can end the app, so the results go to a file one probe at a time: the id before the
// probe starts and its text after it ends, so that a line without a result names the probe that ended the
// app. The file survives the launch, and the page shows it again after the next one.
internal sealed class JitLayoutSuite
{
    public const string ResultsFileName = "layout-suite.txt";

    private const uint PlanSuite = 1;
    private const uint PlanSmall = 2;

    private static readonly (string Id, uint Probe)[] s_standardPlanProbes =
    [
        ("E0", 1), ("E1", 2), ("E2", 3), ("A0", 4), ("A1", 5), ("B1", 6), ("B2", 7), ("B3", 8), ("B4", 9),
        ("B5", 10), ("B6", 11), ("B7", 12), ("U1", 13), ("U2", 14), ("P2b", 15), ("Z", 20),
    ];

    private static readonly (string Id, uint Probe)[] s_smallPlanProbes =
    [
        ("S1", 16), ("S2", 17), ("S3", 18), ("S4", 19), ("Z", 20),
    ];

    private readonly string _resultsPath;
    private readonly string _commit;
    private uint _plan;
    private int _running;

    public JitLayoutSuite(string cachesFolder, string commit)
    {
        _resultsPath = Path.Combine(cachesFolder, ResultsFileName);
        _commit = commit.Length > 7 ? commit[..7] : commit;
    }

    public DeveloperToolViewModel CreatePage(ILog log) => new(
        "JIT layout suite",
        "Runs the L4 layout suite on the JIT code pool in two launches. Launch 2: open this page, tap Prepare launch 2, then enable JIT in JIT setup, come back and tap Run the layout suite. Launch 3: relaunch the app, tap Prepare launch 3, enable JIT, Run the layout suite. Prepare must come before Enable JIT; if it is refused, relaunch the app. The suite changes the pool for good: relaunch before any session. Each probe's result is saved before the next starts, so a line that ends with a probe's id and no result shows which probe ended the app.",
        [
            new DeveloperAction("Prepare launch 2: standard pool", _ => Task.FromResult(Prepare(PlanSuite))),
            new DeveloperAction("Prepare launch 3: small regions", _ => Task.FromResult(Prepare(PlanSmall))),
            new DeveloperAction("Run the layout suite", cancellationToken => Task.Run(() => Run(cancellationToken), cancellationToken)),
            new DeveloperAction("Show the saved results", _ => Task.FromResult(ShowSaved())),
        ],
        log);

    private string Prepare(uint plan)
    {
        var launch = LaunchOf(plan);
        try
        {
            HostTestExports.SetJitLayoutPlan(plan);
        }
        catch (HostException exception) when (exception.Status is HostStatus.JitState)
        {
            return "Not prepared: the JIT code pool was already requested in this launch. Relaunch the app, then prepare before you enable JIT.";
        }

        _plan = plan;
        return string.Create(CultureInfo.InvariantCulture, $"Prepared launch {launch}. Enable JIT now (JIT setup), then come back and run the layout suite.");
    }

    private string Run(CancellationToken cancellationToken)
    {
        if (_plan == 0)
        {
            return "Not run: prepare launch 2 or launch 3 first, before JIT is enabled. Relaunch the app if JIT is enabled already.";
        }

        if (Interlocked.Exchange(ref _running, 1) != 0)
        {
            return "Not run: the suite is running.";
        }

        try
        {
            var text = new StringBuilder();
            var header = string.Create(
                CultureInfo.InvariantCulture,
                $"Layout suite, launch {LaunchOf(_plan)}, {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss} UTC, commit {_commit}");
            File.AppendAllText(_resultsPath, header + "\n");
            text.AppendLine(header);
            foreach (var (id, probe) in _plan == PlanSuite ? s_standardPlanProbes : s_smallPlanProbes)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // The id first, on disk, so that an end of the app during the probe leaves it as the last word.
                File.AppendAllText(_resultsPath, id + ": ");
                var result = RunProbe(probe, out var stop);
                File.AppendAllText(_resultsPath, result.TrimEnd() + "\n");
                text.Append(id).Append(": ").AppendLine(result.TrimEnd());
                if (stop)
                {
                    break;
                }
            }

            return text.ToString().TrimEnd();
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }

    private static string RunProbe(uint probe, out bool stop)
    {
        stop = false;
        try
        {
            return HostTestExports.RunJitLayoutSuiteProbe(probe);
        }
        catch (HostException exception) when (exception.Status == HostStatus.JitNotReady)
        {
            stop = true;
            return "Not run: the JIT code pool is not ready. Open JIT setup and enable JIT first.";
        }
        catch (HostException exception) when (exception.Status == HostStatus.Busy)
        {
            stop = true;
            return "Not run: a session is running and uses the pool, or another probe is.";
        }
        catch (HostException exception)
        {
            return string.Create(CultureInfo.InvariantCulture, $"FAIL: the host refused the probe with {exception.Status}.");
        }
    }

    private string ShowSaved()
    {
        try
        {
            return File.Exists(_resultsPath) ? File.ReadAllText(_resultsPath).TrimEnd() : "No saved results yet.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return "The saved results could not be read.";
        }
    }

    private static int LaunchOf(uint plan) => plan == PlanSuite ? 2 : 3;
}
