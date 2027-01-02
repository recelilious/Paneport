// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.DeviceTest;
using Xunit;

namespace Paneport.Core.Tests;

// The text side of the device test flavor's Vulkan probe, compiled into this project because the flavor
// itself builds only with the iOS workload.
public sealed class VulkanProbeReportTests
{
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";

    private static readonly string s_header = VulkanProbeReport.Header(
        new DateTimeOffset(2027, 1, 2, 3, 4, 5, TimeSpan.Zero), Commit, "27.4", "24E1", "iPhone18,1");

    [Fact]
    public void TheHeaderNamesTheBuildAndTheDevice()
    {
        Assert.Equal(
            "Vulkan probe run, 2027-01-02 03:04:05 UTC, commit 0123456, iOS 27.4 (24E1), iPhone18,1",
            s_header);
        var run = new VulkanProbeRun(s_header, new Dictionary<string, string>(), null);
        Assert.True(VulkanProbeReport.IsFrom(run, Commit));
        Assert.False(VulkanProbeReport.IsFrom(run, "fedcba9876543210"));
    }

    [Fact]
    public void TheLastRunIsReadAndTheDriversMessagesArePassedOver()
    {
        var text = $"{s_header}\nM1 PASS old\n{s_header}\n" +
            "M1 start\nM1 PASS metal4=yes\nvulkan warning: something\nK4 start\nvulkan error: mach_vm_remap failed: 4\n";

        var run = VulkanProbeReport.ParseLast(text)!;

        Assert.Equal("PASS metal4=yes", Assert.Single(run.Results).Value);
        Assert.Equal("K4", run.Pending);
        Assert.Equal("M2", VulkanProbeReport.Next(run)!.Id);
    }

    [Fact]
    public void AFileWithoutARunHasNone() => Assert.Null(VulkanProbeReport.ParseLast("vulkan error: x\n"));

    [Fact]
    public void ARowThatEndedTheAppCountsAsDone()
    {
        var run = VulkanProbeReport.ParseLast($"{s_header}\r\nK1 start\r\nK1 ended the app\r\n")!;

        Assert.Null(run.Pending);
        Assert.Equal(VulkanProbeReport.Ended, run.Results["K1"]);
    }

    [Fact]
    public void K9ComesRightAfterK4AndTheFastLibraryBeforeTheOther()
    {
        var ids = VulkanProbeReport.Rows.Select(row => row.Id).ToList();

        Assert.Equal("K9", ids[ids.IndexOf("K4") + 1]);
        Assert.Equal(["K10f", "K11f", "K10", "K11", "K8"], ids.TakeLast(5));
        Assert.Equal(["K10f", "K11f"], VulkanProbeReport.Rows.Where(row => row.Fast).Select(row => row.Id));
    }

    [Theory]
    [InlineData("PASS 64k=kept", 0u)]
    [InlineData("FAIL vkMapMemory=VK_ERROR_MEMORY_MAP_FAILED(-5)", 1u)]
    [InlineData(VulkanProbeReport.Ended, 1u)]
    public void AFailedPlainMapTurnsImportOn(string k4, uint flags) =>
        Assert.Equal(flags, VulkanProbeReport.Flags(new Dictionary<string, string> { ["K4"] = k4 }));

    [Fact]
    public void AllGreenIsGo()
    {
        var lines = VulkanProbeReport.Verdict(Run());

        Assert.StartsWith("Verdict: GO", lines[0], StringComparison.Ordinal);
        Assert.Equal("median_ms (K10f): 12.5, green", lines[1]);
        Assert.Equal("kb_each (K10f): 100, green", lines[2]);
        Assert.Equal("fps (K11f): 150, green", lines[3]);
        Assert.Equal("kb_per_frame (K11f): 0.3, green", lines[4]);
        Assert.StartsWith("K2: nothing", lines[5], StringComparison.Ordinal);
        Assert.Equal("With asserts: K10 PASS; K11 PASS.", lines[6]);
        Assert.Equal(VulkanProbeReport.NotRepresentative, lines[^1]);
    }

    [Theory]
    [InlineData("K10f", "PASS median_ms=20.01 kb_each=100", "Verdict: OPEN")]
    [InlineData("K10f", "PASS median_ms=80.5 kb_each=100", "Verdict: STOP: too slow or too big: median_ms.")]
    [InlineData("K10f", "PASS median_ms=5 kb_each=1025", "Verdict: STOP: too slow or too big: kb_each.")]
    [InlineData("K11f", "PASS fps=59.9 kb_per_frame=0", "Verdict: STOP: too slow or too big: fps.")]
    [InlineData("K11f", "PASS fps=60 kb_per_frame=0", "Verdict: OPEN: yellow: fps.")]
    [InlineData("K11f", "PASS fps=200 kb_per_frame=30.5", "Verdict: OPEN: yellow: kb_per_frame.")]
    [InlineData("K11f", "PASS fps=200 kb_per_frame=-2.5", "Verdict: GO")]
    [InlineData("K11f", "PASS fps=30 kb_per_frame=0 hot=yes low_power=no", "Verdict: No verdict: fps is red, but")]
    [InlineData("K11f", "PASS fps=30 kb_per_frame=0 hot=no low_power=yes", "Verdict: No verdict: fps is red, but")]
    [InlineData("K11f", "PASS fps=30 kb_per_frame=0 hot=no low_power=no", "Verdict: STOP")]
    [InlineData("K10f", "PASS median_ms=5 kb_each=2000 hot=yes low_power=no", "Verdict: STOP")]
    [InlineData("K11f", "FAIL fps=200 depth@640,360=0/0/0_wanted_255/51/0", "Verdict: STOP: K11f drew a wrong picture.")]
    [InlineData("K11f", "FAIL stopped=time frames=90", "Verdict: STOP: too slow: K11f")]
    [InlineData("K11f", "FAIL vkQueueSubmit2=x", "Verdict: No verdict: no numbers: K11f FAIL vkQueueSubmit2=x.")]
    [InlineData("K10f", VulkanProbeReport.Ended, "Verdict: No verdict: no numbers: K10f ended the app.")]
    public void TheNumbersDecideWhenTheRowsPass(string id, string result, string start) =>
        Assert.StartsWith(start, VulkanProbeReport.Verdict(Run((id, result)))[0], StringComparison.Ordinal);

    [Fact]
    public void ALibraryThatDidNotLoadGivesNoVerdict() => Assert.StartsWith(
        "Verdict: No verdict: the library did not load: FAIL dlopen",
        VulkanProbeReport.Verdict(Run(("K0", "FAIL dlopen: x")))[0],
        StringComparison.Ordinal);

    [Theory]
    [InlineData("M1", "PASS metal4=no")]
    [InlineData("K1", "FAIL devices=0")]
    [InlineData("K3", VulkanProbeReport.Ended)]
    [InlineData("K5", "FAIL gpu_fill=wrong")]
    [InlineData("K6", "FAIL counts=wrong")]
    public void ABasicFailureStops(string id, string result) =>
        Assert.StartsWith("Verdict: STOP", VulkanProbeReport.Verdict(Run((id, result)))[0], StringComparison.Ordinal);

    [Fact]
    public void WithoutAnyWayToReadTheReadingRowsDoNotStopByThemselves() => Assert.StartsWith(
        "Verdict: STOP: no map",
        VulkanProbeReport.Verdict(Run(("K4", "FAIL"), ("K9", "FAIL"), ("K5", "FAIL"), ("K7", "FAIL")))[0],
        StringComparison.Ordinal);

    [Fact]
    public void NoPlacedMapAndACrashingImportSaysSo() => Assert.Contains(
        "K9 ended the app",
        VulkanProbeReport.Verdict(Run(("K7", "FAIL"), ("K9", VulkanProbeReport.Ended)))[0],
        StringComparison.Ordinal);

    [Fact]
    public void AFailedPlainMapWithImportIsTheFirstRepair() => Assert.StartsWith(
        "Verdict: REPAIR (1)",
        VulkanProbeReport.Verdict(Run(("K4", "FAIL"), ("K7", "FAIL")))[0],
        StringComparison.Ordinal);

    [Fact]
    public void AFailedPlacedMapWithImportIsTheSecondRepair() => Assert.StartsWith(
        "Verdict: REPAIR (2)",
        VulkanProbeReport.Verdict(Run(("K7", "FAIL start=another_address")))[0],
        StringComparison.Ordinal);

    // K4 and K7 go through the same function of the driver.
    [Fact]
    public void AFailedPlainMapWithAPlacedMapIsNoRepair() => Assert.StartsWith(
        "Verdict: No verdict: these rows did not pass: K4.",
        VulkanProbeReport.Verdict(Run(("K4", VulkanProbeReport.Ended)))[0],
        StringComparison.Ordinal);

    [Theory]
    [InlineData("K7")]
    [InlineData("K2")]
    public void ARedNumberComesBeforeTheRepairsAndTheOtherRows(string failed) => Assert.StartsWith(
        "Verdict: STOP: too slow or too big: kb_each.",
        VulkanProbeReport.Verdict(Run((failed, "FAIL"), ("K10f", "PASS median_ms=5 kb_each=3000")))[0],
        StringComparison.Ordinal);

    [Fact]
    public void AnAssertThatEndedTheAppIsNamedUnderTheVerdict() => Assert.Contains(
        "With asserts: K10 PASS; K11 ended the app.",
        VulkanProbeReport.Verdict(Run(("K11", VulkanProbeReport.Ended))));

    [Fact]
    public void ARowThatTheAppLeftRunsAgain()
    {
        var run = VulkanProbeReport.ParseLast($"{s_header}\nM1 PASS x\nM2 start\nM2 left the front\n")!;

        Assert.Null(run.Pending);
        Assert.Equal("M2", VulkanProbeReport.Next(run)!.Id);
    }

    [Fact]
    public void TheConditionsAreReadBack() =>
        Assert.Equal(" hot=yes low_power=no", VulkanProbeReport.Conditions(true, false));

    [Fact]
    public void AnythingElseNamesTheRows()
    {
        var lines = VulkanProbeReport.Verdict(Run(("K2", "FAIL missing: geometryShader")));

        Assert.Equal("Verdict: No verdict: these rows did not pass: K2.", lines[0]);
        Assert.Contains("K2: FAIL missing: geometryShader", lines);
    }

    // A finished run in which every row passed with green numbers, but for the rows given.
    private static VulkanProbeRun Run(params (string Id, string Result)[] changes)
    {
        var results = VulkanProbeReport.Rows.ToDictionary(row => row.Id, _ => "PASS", StringComparer.Ordinal);
        results["M1"] = "PASS metal4=yes apple10=yes";
        results["K10f"] = "PASS count=500 median_ms=12.5 p95_ms=20 kb_each=100";
        results["K11f"] = "PASS fps=150 low1_fps=100 kb_per_frame=0.3";
        foreach (var (id, result) in changes)
        {
            results[id] = result;
        }

        return new VulkanProbeRun(s_header, results, null);
    }
}
