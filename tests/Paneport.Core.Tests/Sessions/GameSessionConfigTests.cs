// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Input;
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
    public void TheTouchLayoutOfTheEntryReachesTheConfiguration()
    {
        // An entry that names none gives the standard layout; one that names a layout keeps its name,
        // whether or not this build ships it, and the overlay decides what it shows (input.md section 10).
        var (silent, _) = Create(Settings(), "en-US");
        var (named, problem) = Create(Settings() with { TouchLayout = "wide-left" }, "en-US");

        Assert.Equal(PadLayout.StandardName, silent!.TouchLayout);
        Assert.Null(problem);
        Assert.Equal("wide-left", named!.TouchLayout);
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
        })
        {
            var (config, problem) = Create(settings, "en-US");

            Assert.Null(config);
            Assert.NotNull(problem);
        }
    }

    // Program bin/game.exe: only its own folder, or none, is a working directory (steam-classification.md section 10).
    [Theory]
    [InlineData(null, true)]
    [InlineData("bin", true)]
    [InlineData("bin/", true)]
    [InlineData(".", false)]
    [InlineData("", false)]
    [InlineData("other", false)]
    [InlineData("bin/sub", false)]
    [InlineData("..", false)]
    public void AProgramInASubfolderStartsInItsOwnFolder(string? workingDirectory, bool accepted)
    {
        var plain = Settings();
        var (config, problem) = Create(
            plain with { Executable = plain.Executable! with { WorkingDirectory = workingDirectory } }, "en-US");

        Assert.Equal(accepted, config is not null);
        Assert.Equal(accepted, problem is null);
    }

    // Program game.exe in the install folder.
    [Theory]
    [InlineData(null, true)]
    [InlineData(".", true)]
    [InlineData("", true)]
    [InlineData("./", true)]
    [InlineData("bin", false)]
    [InlineData("other", false)]
    public void AProgramInTheInstallFolderStartsThere(string? workingDirectory, bool accepted)
    {
        var plain = Settings();
        var (config, _) = Create(
            plain with { Executable = new ExecutableSpec { Path = "game.exe", WorkingDirectory = workingDirectory } }, "en-US");

        Assert.Equal(accepted, config is not null);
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
