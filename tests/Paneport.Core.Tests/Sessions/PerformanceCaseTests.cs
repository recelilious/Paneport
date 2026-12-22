// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;
using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// S6.6.2 and S6.6.3: the runtime harness's cases for the translator options and the render scale. The
// harness cannot run .NET, so its cases hold the values that the app would pass, and these tests hold the
// cases to what GameSessionConfig and GameGraphics produce.
public sealed class PerformanceCaseTests
{
    private static readonly TitleId s_id = TitleId.Local("orchard");

    // Each case runs the checksum benchmark with one set of translator options, and the options that
    // make its variables. With the default case, checksum, they are the default set, each option alone
    // away from its default, and all three set; the other combinations are not run.
    [Theory]
    [InlineData("checksum_tso_off.json", "TSOEnabled=0")]
    [InlineData("checksum_vector_tso.json", "VectorTSOEnabled=1")]
    [InlineData("checksum_memcpy_tso.json", "MemcpySetTSOEnabled=1")]
    [InlineData("checksum_tso_all.json", "TSOEnabled=1;VectorTSOEnabled=1;MemcpySetTSOEnabled=1")]
    [InlineData("checksum_half_barrier_off.json", "HalfBarrierTSOEnabled=0")]
    [InlineData("checksum_multiblock_off.json", "Multiblock=0")]
    public void AChecksumCaseSetsTheVariablesThatTheAppPassesForItsOptions(string file, string options)
    {
        using var document = CaseOfOptions(file, options);

        // The benchmark and what it must print are the default case's.
        using var baseline = JsonDocument.Parse(File.ReadAllBytes(Runtime("cases", "checksum.json")));
        Assert.Equal(baseline.RootElement.GetProperty("program").GetString(), document.RootElement.GetProperty("program").GetString());
        Assert.Equal(baseline.RootElement.GetProperty("expected").GetString(), document.RootElement.GetProperty("expected").GetString());
        Assert.Equal(baseline.RootElement.GetProperty("exit_code").GetInt32(), document.RootElement.GetProperty("exit_code").GetInt32());
    }

    // S8.4.3: the program of x87.json prints 64 bits of a significand, and with the option 53, so the
    // two cases show that the option reaches the translator and changes what it does.
    [Fact]
    public void TheX87CaseSetsTheVariableThatTheAppPassesForItsOption()
    {
        using var reduced = CaseOfOptions("x87_reduced.json", "X87ReducedPrecision=1");
        using var full = JsonDocument.Parse(File.ReadAllBytes(Runtime("cases", "x87.json")));

        Assert.Equal(full.RootElement.GetProperty("program").GetString(), reduced.RootElement.GetProperty("program").GetString());
        Assert.False(full.RootElement.TryGetProperty("environment", out _));
        Assert.Contains("keeps 64 bits", File.ReadAllText(Runtime("expected", "x87.txt")), StringComparison.Ordinal);
        Assert.Contains("keeps 53 bits", File.ReadAllText(Runtime("expected", "x87_reduced.txt")), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryTranslatorOptionHasACase()
    {
        var variables = Directory.GetFiles(Runtime("cases"), "*.json").SelectMany(file =>
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(file));
            return document.RootElement.TryGetProperty("environment", out var environment)
                ? environment.EnumerateObject().Select(variable => variable.Name).ToArray()
                : [];
        }).ToHashSet(StringComparer.Ordinal);

        Assert.All(TranslatorOptions.All, option => Assert.Contains(option.Variable, variables));
    }

    // Reads a case and holds its variables to what the app makes of a title's translator options.
    private static JsonDocument CaseOfOptions(string file, string options)
    {
        var translator = options.Split(';').Select(pair => pair.Split('=')).ToDictionary(pair => pair[0], pair => pair[1]);
        var settings = CompatPrecedence.Merge(s_id, null, new TitleEntry
        {
            Id = new TitleEntryId { Slug = "orchard", ExeSha256 = [new string('a', 64)] },
            Executable = new ExecutableSpec { Path = "game.exe" },
            Architecture = TitleArchitecture.X64,
            Translator = translator,
        });
        var (config, problem) = GameSessionConfig.Create(settings, "/library/local-orchard", "en-US", "/caches", 120, ScreenPixels.Unknown);
        var document = JsonDocument.Parse(File.ReadAllBytes(Runtime("cases", file)));
        var harness = document.RootElement;

        Assert.Null(problem);
        var passed = config!.Environment.Where(variable => variable.Key.StartsWith("FEX_", StringComparison.Ordinal));
        Assert.Equal(
            harness.GetProperty("environment").EnumerateObject().Select(variable => KeyValuePair.Create(variable.Name, variable.Value.GetString()!)),
            passed);
        Assert.Equal(translator.Count, passed.Count());
        return document;
    }

    [Fact]
    public void EveryChecksumCaseOfTheOptionSetsIsHeldToTheApp()
    {
        // A new case of the family must be added to the test above, so that it cannot hold values that
        // the app never passes.
        var files = Directory.GetFiles(Runtime("cases"), "checksum_*.json").Select(Path.GetFileName).Order(StringComparer.Ordinal);

        Assert.Equal(
            [
                "checksum_half_barrier_off.json", "checksum_memcpy_tso.json", "checksum_multiblock_off.json",
                "checksum_tso_all.json", "checksum_tso_off.json", "checksum_vector_tso.json",
            ],
            files);
    }

    // The case d3d11_triangle_half runs the triangle on the monitor that a render scale of 0.5 makes on
    // the screen of d3d11_triangle: the same points at half the scale. The harness's scale is a whole
    // number, so the case names the monitor's pixels as its points.
    [Fact]
    public void TheHalfSizeTriangleCaseIsTheMonitorThatTheRenderScaleMakes()
    {
        using var full = JsonDocument.Parse(File.ReadAllBytes(Runtime("cases", "d3d11_triangle.json")));
        using var half = JsonDocument.Parse(File.ReadAllBytes(Runtime("cases", "d3d11_triangle_half.json")));
        var screen = full.RootElement.GetProperty("display");
        var monitor = half.RootElement.GetProperty("display");
        var graphics = new GameGraphics(0.5, MetalFxMode.Off, null);
        var hostScale = graphics.HostScale(screen.GetProperty("scale").GetDouble());

        Assert.Equal(1.5, hostScale);
        Assert.Equal(
            screen.GetProperty("width").GetInt32() * hostScale / monitor.GetProperty("scale").GetDouble(),
            monitor.GetProperty("width").GetInt32());
        Assert.Equal(
            screen.GetProperty("height").GetInt32() * hostScale / monitor.GetProperty("scale").GetDouble(),
            monitor.GetProperty("height").GetInt32());
        Assert.Equal(screen.GetProperty("refresh_rate").GetInt32(), monitor.GetProperty("refresh_rate").GetInt32());

        // The program, its arguments, the colors that the layer must show and the output are the full
        // size case's, so a pass shows that the same picture comes out at the smaller size.
        foreach (var name in new[] { "program", "arguments", "image", "expected" })
        {
            Assert.Equal(full.RootElement.GetProperty(name).GetRawText(), half.RootElement.GetProperty(name).GetRawText());
        }
    }

    // The case d3d11_triangle_cap runs the triangle with a frame rate cap, on the screen of
    // d3d11_triangle. The cap divides that screen's refresh rate, so the app passes it to DXMT, and the
    // case names the variable that the app makes of it. The harness measures the times of the presents
    // against frame_rate_cap, which is the cap that the entry would hold.
    [Fact]
    public void TheCapCaseHoldsTheVariableThatTheAppPassesForItsCap()
    {
        using var capped = JsonDocument.Parse(File.ReadAllBytes(Runtime("cases", "d3d11_triangle_cap.json")));
        using var full = JsonDocument.Parse(File.ReadAllBytes(Runtime("cases", "d3d11_triangle.json")));
        var harness = capped.RootElement;
        var cap = harness.GetProperty("frame_rate_cap").GetInt32();
        var refreshRate = harness.GetProperty("display").GetProperty("refresh_rate").GetInt32();
        var settings = CompatPrecedence.Merge(s_id, null, new TitleEntry
        {
            Id = new TitleEntryId { Slug = "orchard", ExeSha256 = [new string('a', 64)] },
            Executable = new ExecutableSpec { Path = "game.exe" },
            Architecture = TitleArchitecture.X64,
            Graphics = new GraphicsSettings { FrameRateCap = cap },
        });

        var (config, problem) = GameSessionConfig.Create(
            settings, "/library/local-orchard", "en-US", "/caches", refreshRate, ScreenPixels.Unknown);

        Assert.Null(problem);
        Assert.True(GameGraphics.CapDivides(cap, refreshRate));
        Assert.Equal(cap, config!.Graphics.FrameRateCap);
        Assert.Equal(
            harness.GetProperty("environment").EnumerateObject().Select(variable => KeyValuePair.Create(variable.Name, variable.Value.GetString()!)),
            config.Environment.Where(variable => variable.Key == "DXMT_CONFIG"));

        // The screen, the colors that the layer must show and the output lines are the full speed case's,
        // apart from the number of frames, so that a pass shows the same picture at the capped speed.
        Assert.Equal(full.RootElement.GetProperty("display").GetRawText(), harness.GetProperty("display").GetRawText());
        Assert.Equal(full.RootElement.GetProperty("image").GetRawText(), harness.GetProperty("image").GetRawText());
        var frames = harness.GetProperty("arguments")[1].GetString();
        Assert.Equal("--frames", harness.GetProperty("arguments")[0].GetString());
        Assert.Equal(
            File.ReadAllLines(Runtime("expected", "d3d11_triangle.txt")).Select(line => line.Replace("1000", frames, StringComparison.Ordinal)),
            File.ReadAllLines(Runtime("expected", "d3d11_triangle_cap.txt")));
    }

    // S8.4.1: the case d3d11_triangle_upscaled is the half size triangle with MetalFX on the screen of
    // d3d11_triangle: the game's monitor stays small, and the picture that reaches the layer has the
    // screen's own pixels.
    [Fact]
    public void TheUpscaledCaseHoldsTheVariablesThatTheAppPassesForMetalFx()
    {
        using var upscaled = JsonDocument.Parse(File.ReadAllBytes(Runtime("cases", "d3d11_triangle_upscaled.json")));
        using var half = JsonDocument.Parse(File.ReadAllBytes(Runtime("cases", "d3d11_triangle_half.json")));
        using var full = JsonDocument.Parse(File.ReadAllBytes(Runtime("cases", "d3d11_triangle.json")));
        var harness = upscaled.RootElement;
        var screen = full.RootElement.GetProperty("display");
        var pixels = ScreenPixels.Of(
            screen.GetProperty("width").GetDouble(),
            screen.GetProperty("height").GetDouble(),
            screen.GetProperty("scale").GetDouble());
        var settings = CompatPrecedence.Merge(s_id, null, new TitleEntry
        {
            Id = new TitleEntryId { Slug = "orchard", ExeSha256 = [new string('a', 64)] },
            Executable = new ExecutableSpec { Path = "game.exe" },
            Architecture = TitleArchitecture.X64,
            Graphics = new GraphicsSettings { RenderScale = 0.5, MetalFx = MetalFxMode.Spatial },
        });

        var (config, problem) = GameSessionConfig.Create(
            settings, "/library/local-orchard", "en-US", "/caches", 120, pixels);

        Assert.Null(problem);
        Assert.Equal(
            harness.GetProperty("environment").EnumerateObject()
                .Select(variable => KeyValuePair.Create(variable.Name, variable.Value.GetString()!))
                .OrderBy(variable => variable.Key, StringComparer.Ordinal),
            config!.Environment.Where(variable => variable.Key.StartsWith("DXMT_", StringComparison.Ordinal)));
        Assert.Equal(pixels.Width, harness.GetProperty("drawable").GetProperty("width").GetInt32());
        Assert.Equal(pixels.Height, harness.GetProperty("drawable").GetProperty("height").GetInt32());
        foreach (var name in new[] { "program", "arguments", "display", "image", "expected" })
        {
            Assert.Equal(half.RootElement.GetProperty(name).GetRawText(), harness.GetProperty(name).GetRawText());
        }
    }

    private static string Runtime(params string[] parts) =>
        CompatTestFiles.Repository(["tests", "runtime", .. parts]);
}
