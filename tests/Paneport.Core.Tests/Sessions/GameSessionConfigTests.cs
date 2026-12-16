// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// S6.5.4: what a session starts with, from the effective settings and the app's locale.
public sealed class GameSessionConfigTests
{
    private static readonly TitleId s_id = TitleId.Local("orchard");

    [Fact]
    public void TheConfigurationFollowsTheEntryAndTheLocale()
    {
        var (config, problem) = Create(Settings(), "de-DE");

        Assert.Null(problem);
        Assert.Equal(
            [
                new("LANG", "de_DE.UTF-8"),
                new("LC_ALL", "de_DE.UTF-8"),
                new("WINEDLLOVERRIDES", "xinput1_1,xinput1_2,xinput1_3,xinput1_4,xinput9_1_0=b"),
            ],
            config!.Environment);
        Assert.Equal("shared", config.PrefixName);
        Assert.Equal("bin/game.exe", config.Program);
        Assert.Equal(["--fullscreen", "two words"], config.Arguments);
        Assert.Equal(Path.Combine("/caches", "local-orchard"), config.ShaderCacheFolder);
        Assert.Equal(640u, config.JitPoolMiB);
        Assert.Equal(900, config.MemoryEstimateMiB);
        Assert.Equal(60, config.Graphics.FrameRateCap);
    }

    // The allow list of an entry is empty today; whatever it lets through later, these three are the app's.
    [Fact]
    public void AnEntryCannotReplaceTheVariablesOfTheApp()
    {
        var settings = Settings() with
        {
            Environment = new Dictionary<string, string>
            {
                ["LANG"] = "C",
                ["LC_ALL"] = "C",
                ["OTHER"] = "kept",
                ["WINEDLLOVERRIDES"] = "xinput1_3=n",
            },
        };

        var (config, problem) = Create(settings, "de-DE");

        Assert.Null(problem);
        Assert.Equal(
            [
                new("LANG", "de_DE.UTF-8"),
                new("LC_ALL", "de_DE.UTF-8"),
                new("OTHER", "kept"),
                new("WINEDLLOVERRIDES", "xinput1_1,xinput1_2,xinput1_3,xinput1_4,xinput9_1_0=b"),
            ],
            config!.Environment);
    }

    [Fact]
    public void AnIsolatedPrefixIsNamedAfterTheTitle()
    {
        var (config, _) = Create(Settings() with { Prefix = PrefixMode.Isolated }, "en-US");

        Assert.Equal("local-orchard", config!.PrefixName);
    }

    [Theory]
    [InlineData("zh-CN", "zh_CN.UTF-8")]
    [InlineData("pt-BR", "pt_BR.UTF-8")]
    [InlineData("xx-XX", "en_US.UTF-8")]
    public void ALocaleTagBecomesAUnixName(string tag, string expected) =>
        Assert.Equal(expected, GameSessionConfig.UnixLocaleOf(tag));

    [Fact]
    public void AProgramThatTheRuntimeCannotStartIsRefused()
    {
        var plain = Settings();
        foreach (var settings in new[]
        {
            plain with { Executable = null },
            plain with { Architecture = null },
            plain with { Architecture = TitleArchitecture.X86 },
            plain with { Executable = plain.Executable! with { WorkingDirectory = "bin" } },
        })
        {
            var (config, problem) = Create(settings, "en-US");

            Assert.Null(config);
            Assert.NotNull(problem);
        }

        Assert.NotNull(Create(plain with { Executable = plain.Executable! with { WorkingDirectory = "." } }, "en-US").Config);
    }

    private static (GameSessionConfig? Config, string? Problem) Create(EffectiveTitleSettings settings, string locale) =>
        GameSessionConfig.Create(settings, "/library/local-orchard", locale, "/caches");

    private static EffectiveTitleSettings Settings() => CompatPrecedence.Merge(s_id, null, new TitleEntry
    {
        Id = new TitleEntryId { Slug = "orchard", ExeSha256 = [new string('a', 64)] },
        Executable = new ExecutableSpec { Path = "bin/game.exe", Arguments = ["--fullscreen", "two words"] },
        Architecture = TitleArchitecture.X64,
        JitPoolMiB = 640,
        MemoryEstimateMiB = 900,
        Graphics = new GraphicsSettings { FrameRateCap = 60 },
    });
}
