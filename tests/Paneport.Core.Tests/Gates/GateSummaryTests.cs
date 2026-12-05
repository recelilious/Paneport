// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Gates;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Gates;

// S2.0.2: the text that a gate page shows and copies into the evidence record: the gate, the
// build, the device, the results and the run's memory and thermal lines.
public sealed class GateSummaryTests
{
    private readonly FakeServices _services = new();

    [Fact]
    public void TheSummaryHoldsTheGateTheBuildTheDeviceTheResultsAndTheMemory()
    {
        _services.Memory.Sample();
        var metrics = new GateRunMetrics();
        using var following = metrics.Follow(_services.Memory);

        var summary = GateSummary.Compose("Transparent overlay", _services.Build, _services.Device, ["Frames: 1,200", "Touches: began 3"], metrics);

        Assert.Equal(
            """
            Gate: Transparent overlay
            Build: Release, Mono, Full ahead-of-time, interpreter: Off
            Version: 0.1.0 (7)
            Commit: 0123456789abcdef0123456789abcdef01234567
            Device: iPhone18,1, iOS 26.1 (23B85)
            Frames: 1,200
            Touches: began 3
            Memory limit: lowest 6,144 MB, highest 6,144 MB
            Game Mode level reached: no
            Peak memory footprint: 1,024 MB
            Highest thermal state: nominal
            Thermal state over time: nominal at 0:00:00
            """.ReplaceLineEndings("\n"),
            summary);
    }

    [Fact]
    public void WithoutMetricsTheSummarySaysThatThereIsNoSample()
    {
        var summary = GateSummary.Compose("SteamKit2 on the device", _services.Build, _services.Device, [], null);

        Assert.EndsWith("\nDevice: iPhone18,1, iOS 26.1 (23B85)\nMemory and thermal state: no sample", summary, StringComparison.Ordinal);
    }

    [Fact]
    public void TheBuildTextNamesTheConfigurationRuntimeCompilationAndInterpreter()
    {
        var build = _services.Build with { Interpreter = "On" };

        Assert.Equal("Release, Mono, Full ahead-of-time, interpreter: On", GateSummary.BuildText(build));
    }
}
