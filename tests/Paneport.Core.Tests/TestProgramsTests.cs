// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Paneport.Core.Tests.Compat;
using Paneport.DeviceTest;
using Xunit;

namespace Paneport.Core.Tests;

// The check of the bundled Windows test programs (tests/device/TestPrograms.cs).
public sealed partial class TestProgramsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("paneport-test-programs-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void ReadsTheProgramsInThePagesOrder()
    {
        Put("threads.exe", "pool.exe", "console.exe", "extra.exe");

        var programs = TestPrograms.Read(_folder);

        Assert.Null(programs.Problem);
        Assert.Equal(
            ["console.exe", "threads.exe", "pool.exe requests", "pool.exe generated", "extra.exe"],
            programs.Programs.Select(program => program.Name));
        Assert.Equal("console.exe", programs.Sample?.Name);
        Assert.Equal(["requests"], programs.Programs[2].Arguments);
        Assert.Equal("pool.exe", programs.Programs[2].File);
    }

    // S8.4.8: a listed program is not shown again without its arguments, so its plain run has a row too.
    [Fact]
    public void TheLettersCanBeCheckedOnThePhone()
    {
        Put("console.exe", "text.exe");

        var programs = TestPrograms.Read(_folder);

        Assert.Equal(
            ["console.exe", "text.exe", "text.exe cjk", "text.exe cjk-directwrite", "text.exe cjk-gdiplus"],
            programs.Programs.Select(program => program.Name));
    }

    // S5.0.1: the programs that draw to the display ask the console for the game screen.
    [Fact]
    public void OnlyTheProgramsThatDrawUseTheDisplayAndTheTriangleHasTheLongRuns()
    {
        Put("console.exe", "window.exe", "d3d11_triangle.exe", "small_window.exe", "tone.exe", "smoke.exe", "extra.exe");

        var programs = TestPrograms.Read(_folder);

        Assert.Null(programs.Problem);
        Assert.Equal(
            [
                "console.exe",
                "window.exe",
                "d3d11_triangle.exe",
                "d3d11_triangle.exe --seconds 60",
                "d3d11_triangle.exe --seconds 720",
                "small_window.exe --demo",
                "tone.exe",
                "tone.exe --xaudio2",
                "tone.exe --seconds 30",
                "smoke.exe",
                "smoke.exe --seconds 600",
                "smoke.exe --pixel-constants --seconds 20",
                "extra.exe",
            ],
            programs.Programs.Select(program => program.Name));
        Assert.Equal(
            ["window.exe", "d3d11_triangle.exe", "d3d11_triangle.exe --seconds 60", "d3d11_triangle.exe --seconds 720", "small_window.exe --demo", "smoke.exe", "smoke.exe --seconds 600", "smoke.exe --pixel-constants --seconds 20"],
            programs.Programs.Where(program => program.UsesDisplay).Select(program => program.Name));
        var twelve = Assert.Single(programs.Programs, program => program.Name.EndsWith("720", StringComparison.Ordinal));
        Assert.Equal(["--seconds", "720"], twelve.Arguments);
        Assert.Equal("d3d11_triangle.exe", twelve.File);
        Assert.Contains("12 minutes", twelve.Description, StringComparison.Ordinal);
        var gate = Assert.Single(programs.Programs, program => program.Name == "smoke.exe --seconds 600");
        Assert.Equal(["--seconds", "600"], gate.Arguments);
        Assert.Contains("10 minutes", gate.Description, StringComparison.Ordinal);
        Assert.DoesNotContain("attaches no display", programs.Programs.Single(program => program.Name == "window.exe").Description, StringComparison.Ordinal);
    }

    // S8.4.10: one opening of the app runs all graphics checks, so the rows of the runner come before
    // the programs that it starts, and they need no display.
    [Fact]
    public void TheRunnerOfTheGraphicsChecksComesBeforeThem()
    {
        Put("console.exe", "d3d11_draws.exe", "window.exe", "in_turn.exe");

        var programs = TestPrograms.Read(_folder);

        Assert.Null(programs.Problem);
        Assert.Equal(
            ["console.exe", "in_turn.exe graphics", "in_turn.exe graphics32", "window.exe", "d3d11_draws.exe", "d3d11_draws.exe bc"],
            programs.Programs.Select(program => program.Name));
        var runners = programs.Programs.Where(program => program.File == "in_turn.exe").ToList();
        Assert.Equal(["graphics"], runners[0].Arguments);
        Assert.Equal(["graphics32"], runners[1].Arguments);
        Assert.All(runners, program => Assert.False(program.UsesDisplay));
        Assert.All(runners, program => Assert.Contains("shows nothing", program.Description, StringComparison.Ordinal));
    }

    // Where the package lacks a program that the runner starts, the phone finds out only in the run. So
    // the list in the runner's source, the 32-bit programs that the package gets and the rows here
    // have to agree.
    [Fact]
    public void ThePackageHoldsEveryProgramThatTheRunnerStarts()
    {
        var source = File.ReadAllText(CompatTestFiles.Repository("tests", "win32", "programs", "in_turn.c")).ReplaceLineEndings("\n");
        var start = source.IndexOf("graphics[] = {", StringComparison.Ordinal);
        Assert.True(start >= 0);
        var list = source[start..source.IndexOf("\n};", start, StringComparison.Ordinal)];
        var runs = RunOfList().Matches(list).Select(match => (File: match.Groups[1].Value, Arguments: match.Groups[2].Value)).ToList();
        var script = File.ReadAllText(CompatTestFiles.Repository("eng", "mac", "stage-test-programs.sh"));
        var staged = StagedPrograms().Match(script).Groups[1].Value.Split(' ');
        Put(["in_turn.exe", .. runs.Select(run => run.File).Distinct(), .. runs.Select(run => "x86_" + run.File).Distinct()]);

        var programs = TestPrograms.Read(_folder);

        Assert.Null(programs.Problem);
        Assert.Equal(runs.Count, list.Split(".file").Length - 1);
        Assert.Contains($" {runs.Count} runs ", programs.Programs.Single(program => program.Name == "in_turn.exe graphics").Description, StringComparison.Ordinal);
        Assert.All(runs, run => Assert.Contains(Path.GetFileNameWithoutExtension(run.File), staged));
        Assert.All(programs.Programs, program => Assert.NotEmpty(program.Description));
    }

    // The 32-bit programs that in_turn.exe graphics32 starts (eng/mac/stage-test-programs.sh) have a
    // row of their own too, and none needs the display.
    [Fact]
    public void The32BitGraphicsChecksHaveDescriptions()
    {
        string[] files =
        [
            "x86_dxgi_calls.exe", "x86_d3d11_calls.exe", "x86_d3d11_draws.exe", "x86_d3d11_scenes.exe", "x86_d3d11_compute.exe", "x86_direct2d.exe",
            "x86_d3d10_draws.exe", "x86_d3d10_stream.exe", "x86_d3d11_edges.exe", "x86_d3d11_rules.exe", "x86_d3d11_stages.exe", "x86_d3dx_textures.exe",
        ];
        Put(files);

        var programs = TestPrograms.Read(_folder);

        Assert.Null(programs.Problem);
        Assert.Equal(files.Order(StringComparer.Ordinal), programs.Programs.Select(program => program.Name).Order(StringComparer.Ordinal));
        Assert.All(programs.Programs, program => Assert.NotEmpty(program.Description));
        Assert.All(programs.Programs, program => Assert.False(program.UsesDisplay));
    }

    // S7.3.1: the two loader programs come after the others, each with a description, and neither
    // draws to the display.
    [Fact]
    public void TheLoaderProgramsHaveDescriptionsAndDoNotUseTheDisplay()
    {
        Put("loader_report_fixed.exe", "smoke.exe", "loader_report.exe", "extra.exe");

        var programs = TestPrograms.Read(_folder);

        Assert.Null(programs.Problem);
        Assert.Equal(
            ["smoke.exe", "smoke.exe --seconds 600", "smoke.exe --pixel-constants --seconds 20", "loader_report.exe", "loader_report_fixed.exe", "extra.exe"],
            programs.Programs.Select(program => program.Name));
        foreach (var program in programs.Programs.Where(program => program.File.StartsWith("loader_report", StringComparison.Ordinal)))
        {
            Assert.NotEmpty(program.Description);
            Assert.False(program.UsesDisplay);
        }
    }

    // The 32-bit programs carry their names with x86_ in front (eng/mac/stage-test-programs.sh).
    [Fact]
    public void The32BitProgramsFollowTheOthersWithDescriptions()
    {
        Put("console.exe", "pool.exe", "x86_pool.exe", "x86_loader_report.exe");

        var programs = TestPrograms.Read(_folder);

        Assert.Null(programs.Problem);
        Assert.Equal(
            ["console.exe", "pool.exe requests", "pool.exe generated", "x86_loader_report.exe", "x86_pool.exe requests", "x86_pool.exe generated"],
            programs.Programs.Select(program => program.Name));
        Assert.All(programs.Programs, program => Assert.NotEmpty(program.Description));
    }

    // L6: without a group modules.exe fails, so the page must offer one row for each group.
    [Fact]
    public void TheModuleProgramHasARowForEachGroup()
    {
        Put("modules.exe", "crypto.exe");

        var programs = TestPrograms.Read(_folder);

        Assert.Equal(
            ["crypto.exe", "modules.exe unity", "modules.exe unreal", "modules.exe gamemaker", "modules.exe launcher", "modules.exe unix"],
            programs.Programs.Select(program => program.Name));
    }

    // The programs of the third work list. The page offers those that say something on a device: the
    // ones that write beside themselves cannot, because the bundle is read-only.
    [Fact]
    public void ThePageOffersWhatGamesDrawSaveAndFailWith()
    {
        Put("console.exe", "saves.exe", "missing_dll.exe", "failures.exe", "d3d11_draws.exe", "d3d11_load.exe", "x86_d3d11_draws.exe", "x86_d3d11_load.exe", "d3d11_scenes.exe", "d3d11_compute.exe", "d3d11_stages.exe", "d3d11_rules.exe", "d3dx_textures.exe", "d3d10_stream.exe", "d3d11_edges.exe", "d3d10_draws.exe", "direct2d.exe", "swap_chains.exe");

        var programs = TestPrograms.Read(_folder);

        Assert.Null(programs.Problem);
        Assert.Equal(
            [
                "console.exe",
                "saves.exe",
                "saves.exe region",
                "missing_dll.exe",
                "failures.exe null-read",
                "failures.exe missing-function",
                "d3d11_draws.exe",
                "d3d11_draws.exe bc",
                "d3d11_load.exe",
                "d3d11_scenes.exe",
                "d3d11_compute.exe",
                "d3d11_compute.exe refused",
                "d3d11_stages.exe",
                "d3d11_stages.exe gaps",
                "d3d11_stages.exe gap-short",
                "d3d11_rules.exe",
                "d3d11_rules.exe --survive ask",
                "d3d11_rules.exe --survive vertices-stages",
                "d3dx_textures.exe",
                "d3d10_stream.exe",
                "d3d11_edges.exe",
                "d3d11_edges.exe no-vertex-shader",
                "d3d10_draws.exe",
                "d3d10_draws.exe --survive gaps",
                "d3d10_draws.exe window",
                "direct2d.exe",
                "direct2d.exe --survive gaps",
                "swap_chains.exe",
                "swap_chains.exe target",
                "swap_chains.exe fullscreen",
                "swap_chains.exe borderless",
                "x86_d3d11_draws.exe",
                "x86_d3d11_load.exe",
            ],
            programs.Programs.Select(program => program.Name));
        Assert.Equal(
            ["d3d11_load.exe", "d3d10_draws.exe window", "swap_chains.exe", "swap_chains.exe target", "swap_chains.exe fullscreen", "swap_chains.exe borderless", "x86_d3d11_load.exe"],
            programs.Programs.Where(program => program.UsesDisplay).Select(program => program.Name));
        Assert.All(programs.Programs, program => Assert.NotEmpty(program.Description));
    }

    [Fact]
    public void AProgramTheTableDoesNotKnowDoesNotUseTheDisplay()
    {
        Put("console.exe", "extra.exe");

        Assert.All(TestPrograms.Read(_folder).Programs, program => Assert.False(program.UsesDisplay));
    }

    [Fact]
    public void AChangedProgramMakesTheListUnusable()
    {
        Put("console.exe", "seh.exe");
        File.AppendAllText(Path.Combine(_folder, "seh.exe"), "x");

        AssertUnusable("seh.exe differs from its SHA-256 in SHA256SUMS.");
    }

    [Fact]
    public void AMissingProgramMakesTheListUnusable()
    {
        Put("console.exe", "seh.exe");
        File.Delete(Path.Combine(_folder, "seh.exe"));

        AssertUnusable("seh.exe is missing.");
    }

    [Theory]
    [InlineData("not a hash")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000  ../console.exe")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000  ")]
    public void AMalformedListIsUnusable(string line)
    {
        File.WriteAllText(Path.Combine(_folder, TestPrograms.SumsFile), line + "\n");

        AssertUnusable("SHA256SUMS is malformed.");
    }

    [Fact]
    public void ANameThatTheListRepeatsIsMalformed()
    {
        Put("console.exe");
        var sums = Path.Combine(_folder, TestPrograms.SumsFile);
        File.AppendAllText(sums, File.ReadAllText(sums));

        AssertUnusable("SHA256SUMS is malformed.");
    }

    [Fact]
    public void AnEmptyListNamesNoProgram()
    {
        Put();

        AssertUnusable("SHA256SUMS names no program.");
    }

    [Fact]
    public void ABuildWithoutProgramsSaysSo()
    {
        AssertUnusable("This build has no Windows test programs.");
        Directory.Delete(_folder);
        AssertUnusable("This build has no Windows test programs.");
        Directory.CreateDirectory(_folder);
    }

    private void AssertUnusable(string problem)
    {
        var programs = TestPrograms.Read(_folder);
        Assert.Equal(problem, programs.Problem);
        Assert.Empty(programs.Programs);
        Assert.Null(programs.Sample);
    }

    private void Put(params string[] names)
    {
        var sums = new StringBuilder();
        foreach (var name in names)
        {
            var content = Encoding.ASCII.GetBytes(name);
            File.WriteAllBytes(Path.Combine(_folder, name), content);
            sums.Append(Convert.ToHexStringLower(SHA256.HashData(content))).Append("  ").Append(name).Append('\n');
        }

        File.WriteAllText(Path.Combine(_folder, TestPrograms.SumsFile), sums.ToString());
    }

    [GeneratedRegex("""\{\.file = "([a-z0-9_]+\.exe)", \.arguments = "([^"]*)"\}""", RegexOptions.CultureInvariant)]
    private static partial Regex RunOfList();

    [GeneratedRegex("""^x86_programs="([^"]+)"$""", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex StagedPrograms();
}
