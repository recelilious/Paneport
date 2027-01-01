// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Library;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// S8.6.4 (docs/design/start-without-steam.md sections 5 and 7): a start without Steam through the
// launch flow, with the Steam side faked: what is refused, the hold of the downloads, the log line,
// and the sentence after an early end.
public sealed class WithoutSteamLaunchTests : IDisposable
{
    private const uint AppId = TestEntries.SteamAppId;

    private const string Sentence = "It was started without Steam, and may need it.";

    private const string Library =
        "0024:err:module:import_dll Library example.dll (which is needed by L\"D:\\\\Orchard.exe\") not found";

    private readonly ImportWorkspace _workspace = new();
    private readonly FakeRuntimeHost _host = new() { JitStatus = new JitStatus { State = JitState.Ready } };
    private readonly FakeGameSession _session = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeFrameSource _frames = new();
    private readonly FakeCloseRequest _closer = new();
    private readonly FakeSteamLaunchSource _steam = new();
    private readonly TemporaryFolder _install = new();
    private readonly GameSessionController _controller;

    public WithoutSteamLaunchTests()
    {
        var entry = TestEntries.Steam() with
        {
            Drm = new DrmClassification { Ceg = CegStatus.No },
            Executable = new ExecutableSpec { Path = "Orchard.exe" },
            Architecture = TitleArchitecture.X64,
        };
        _workspace.Review(
            $"steam-{AppId}", System.Text.Encoding.UTF8.GetString(TitleEntryJson.Write(entry, CompatLayer.Bundled)));
        var jit = new JitFlow(
            _host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, _workspace.Log);
        _controller = new GameSessionController(
            _workspace.Compat,
            _workspace.Importer,
            _host,
            jit,
            new FakePrefixInstaller(),
            _session,
            _session,
            new FakeSettingsStore(),
            Path.Combine(_workspace.Root, "shader-caches"),
            _dispatcher,
            _time,
            _workspace.Log,
            _steam,
            frames: _frames,
            closer: _closer);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _install.Dispose();
        _workspace.Dispose();
    }

    [Fact]
    public async Task AStartWithoutSteamTakesTheDirectPathSaysSoOnceAndKeepsTheDownloadsHeld()
    {
        var hold = await ChosenAsync();

        await _controller.LaunchAsync(TitleId.Steam(AppId), Token);

        Assert.Equal((GameLaunchPhase.Running, ""), (_controller.Phase, _controller.Message));
        Assert.Equal(["Show", "Start", "Launch"], _session.Calls);
        Assert.Null(_controller.StartRefusal);
        Assert.Equal(0, hold.Releases);
        var line = Assert.Single(
            _workspace.Log.Lines, line => line.Message.Contains("without Steam", StringComparison.Ordinal));
        Assert.Equal(
            "A game was started without Steam. Comparing its program files took 17 ms, 3 files, 8192 bytes read.",
            line.Message);
    }

    [Theory]
    [InlineData(SteamStartRefusalKind.NotInLibrary, "", "Paneport does not find this game in your Steam library, so it cannot start now. If it is in another account, sign in with that one.")]
    [InlineData(SteamStartRefusalKind.FilesNotAsSent, "bin/extra.dll", "The game's folder is not as Steam sent it (“bin/extra.dll”). Remove what was added, or remove the game and download it again.")]
    [InlineData(SteamStartRefusalKind.FilesNotAsSent, "", "The game's folder is not as Steam sent it. Remove what was added, or remove the game and download it again.")]
    public async Task ARefusalOfTheChecksStartsNothingAndIsKeptForThePage(
        SteamStartRefusalKind kind, string file, string message)
    {
        await ChosenAsync();
        var refusal = new SteamStartRefusal(kind, file);
        var compared = kind == SteamStartRefusalKind.FilesNotAsSent
            ? new ProgramFilesComparison(ProgramFilesVerdict.Added, file) { Files = 3, BytesRead = 8192, Milliseconds = 17 }
            : null;
        _steam.Preparation = _steam.Preparation! with { WithoutSteam = null, Refusal = refusal, Compared = compared };

        await _controller.LaunchAsync(TitleId.Steam(AppId), Token);

        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);
        Assert.Equal(message, _controller.Message);
        Assert.Equal(refusal, _controller.StartRefusal);
        Assert.Empty(_session.Calls);
        Assert.DoesNotContain(_workspace.Log.Lines, line => line.Message.Contains("extra", StringComparison.Ordinal));
        var logged = Assert.Single(
            _workspace.Log.Lines, line => line.Message.Contains("without Steam", StringComparison.Ordinal));
        Assert.Equal(
            compared is null
                ? "A start without Steam was refused by the check NotInLibrary, before its program files were compared."
                : "A start without Steam was refused by the check FilesNotAsSent. Comparing its program files said Added and took 17 ms, 3 files, 8192 bytes read.",
            logged.Message);

        // The next launch starts from nothing.
        await ChosenAsync();
        await _controller.LaunchAsync(TitleId.Steam(AppId), Token);
        Assert.Null(_controller.StartRefusal);
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
    }

    [Fact]
    public void TheRefusalsAreSaidInChineseToo()
    {
        using var chinese = EnglishTexts.Chinese();

        Assert.Equal(
            "在你的 Steam 里没找到这个游戏，所以现在不能启动。它要是在别的账号里，就用那个账号登录。",
            new SteamStartRefusal(SteamStartRefusalKind.NotInLibrary, string.Empty).Text);
        Assert.Equal(
            "游戏文件夹和 Steam 下载来的不一样（“a.dll”）。把加进去的文件删掉，或者把游戏删了重新下载。",
            new SteamStartRefusal(SteamStartRefusalKind.FilesNotAsSent, "a.dll").Text);
        Assert.Equal("这次没有通过 Steam 启动。这个游戏可能离不开 Steam。", Paneport.Core.Texts.GameEndTexts.MayNeedSteam);
    }

    [Fact]
    public async Task AVerdictWithoutItsChecksStartsNothing()
    {
        await ChosenAsync();
        _steam.Preparation = _steam.Preparation! with { WithoutSteam = null };

        await _controller.LaunchAsync(TitleId.Steam(AppId), Token);

        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);
        Assert.Empty(_session.Calls);
    }

    // The decision can refuse too, as when the scan of the start finds what the page's did not, and
    // an update can become known while the files are compared.
    [Theory]
    [InlineData(SteamLaunchVerdict.Dock, false)]
    [InlineData(SteamLaunchVerdict.UpdatePending, true)]
    public async Task ARefusalOfTheDecisionIsLoggedForAChosenGame(SteamLaunchVerdict verdict, bool afterTheComparison)
    {
        await _workspace.Compat.ChooseWithoutSteamAsync(TitleId.Steam(AppId), chosen: true, Token);
        await ChosenAsync();
        var decision = new SteamLaunchDecision(verdict, [SteamLaunchReason.UpdatePending]);
        var compared = afterTheComparison
            ? new ProgramFilesComparison(ProgramFilesVerdict.Same, string.Empty) { Files = 3, BytesRead = 8192, Milliseconds = 17 }
            : null;
        _steam.Preparation = _steam.Preparation! with { Decision = decision, WithoutSteam = null, Compared = compared };

        await _controller.LaunchAsync(TitleId.Steam(AppId), Token);

        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);
        var logged = Assert.Single(
            _workspace.Log.Lines, line => line.Message.Contains("without Steam", StringComparison.Ordinal));
        Assert.Equal(
            compared is null
                ? $"A start without Steam was refused by the check {verdict}, before its program files were compared."
                : $"A start without Steam was refused by the check {verdict}. Comparing its program files said Same and took 17 ms, 3 files, 8192 bytes read.",
            logged.Message);
    }

    // The checks passed, and what the start is made of refuses it.
    [Fact]
    public async Task ARefusalOfTheLaunchSettingsIsLogged()
    {
        await ChosenAsync();
        File.Delete(Path.Combine(_install.Path, "Orchard.exe"));

        await _controller.LaunchAsync(TitleId.Steam(AppId), Token);

        Assert.Equal((GameLaunchPhase.Refused, LaunchTexts.ProgramMissing), (_controller.Phase, _controller.Message));
        var logged = Assert.Single(
            _workspace.Log.Lines, line => line.Message.Contains("without Steam", StringComparison.Ordinal));
        Assert.Equal(
            "A start without Steam was refused by the check LaunchSettings. Comparing its program files said Same and took 17 ms, 3 files, 8192 bytes read.",
            logged.Message);
    }

    [Theory]
    [InlineData("jit")]
    [InlineData("start")]
    public async Task ALaunchThatGetsNoSessionGivesTheDownloadsBack(string stop)
    {
        var hold = await ChosenAsync();
        if (stop == "jit")
        {
            _host.JitStatus = new JitStatus { State = JitState.NotDebugged };
        }
        else
        {
            _session.StartFailure = "InvalidArgument";
        }

        await _controller.LaunchAsync(TitleId.Steam(AppId), Token);

        Assert.NotEqual(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal(1, hold.Releases);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(0xC0000135)]
    public async Task AnEarlyEndThatThePlayerDidNotAskForSaysThatTheGameMayNeedSteam(long code)
    {
        await RunAsync();
        _time.Advance(TimeSpan.FromSeconds(59));

        End(code);

        Assert.Equal(Sentence, _controller.MayNeedSteamNote);
    }

    // What is named is what was known of the game at its start: a protection that was found, and
    // Steam otherwise. Where there is another program to choose, the words say so.
    [Theory]
    [InlineData("None", false, "It was started without Steam, and may need it.")]
    [InlineData("NotRuledOut", false, "It was started without Steam, and may need it.")]
    [InlineData(
        "Found", false, "It was started without Steam. The game's copy protection may have stopped it.")]
    [InlineData(
        "None",
        true,
        "It was started without Steam, and may need it. You can also choose another program on the game's page.")]
    [InlineData(
        "NotRuledOut",
        true,
        "It was started without Steam, and may need it. You can also choose another program on the game's page.")]
    [InlineData(
        "Found",
        true,
        "It was started without Steam. The game's copy protection may have stopped it. You can also choose another program on the game's page.")]
    public async Task TheSentenceNamesWhatWasKnownAtTheStart(string protection, bool others, string sentence)
    {
        await ChosenAsync();
        _steam.Preparation = _steam.Preparation! with
        {
            WithoutSteam = _steam.Preparation.WithoutSteam! with
            {
                Protection = Enum.Parse<SteamProtection>(protection),
                HasOtherPrograms = others,
            },
        };
        await _controller.LaunchAsync(TitleId.Steam(AppId), Token);

        End(0);

        Assert.Equal(sentence, _controller.MayNeedSteamNote);
    }

    [Fact]
    public void TheWordsOfAProtectionAreSaidInChineseToo()
    {
        using var chinese = EnglishTexts.Chinese();

        Assert.Equal(
            "这个游戏带 Steam 的防拷贝保护，不通过 Steam 多半打不开，不过可以试试。", Paneport.Core.Texts.LaunchTexts.ProtectedCanBeTried);
        Assert.Equal(
            "没法确定这个游戏带不带 Steam 的防拷贝保护，可以直接试试。", Paneport.Core.Texts.LaunchTexts.MaybeProtectedCanBeTried);
        Assert.Equal("它带 Steam 的防拷贝保护，多半打不开。", Paneport.Core.Texts.LaunchTexts.ProtectedQuestion);
        Assert.Equal("它可能带 Steam 的防拷贝保护，不一定打得开。", Paneport.Core.Texts.LaunchTexts.MaybeProtectedQuestion);
        Assert.Equal(
            "这次没有通过 Steam 启动，可能是游戏的防拷贝保护拦住了。", Paneport.Core.Texts.GameEndTexts.MayBeProtected);
        Assert.Equal("也可以在游戏页面换一个程序试试。", Paneport.Core.Texts.GameEndTexts.AnotherProgram);
    }

    // S8.6.6: a browser engine is the far likelier cause. A game on one that showed a picture and ended well ran,
    // so there it is Steam again.
    [Theory]
    [InlineData(false, "This game runs in a web browser of its own, which Paneport most likely cannot run yet.")]
    [InlineData(true, Sentence)]
    public async Task OfAGameOnABrowserEngineOnlyThatIsSaidUnlessItRan(bool presented, string sentence)
    {
        await ChosenAsync();
        await File.WriteAllBytesAsync(Path.Combine(_install.Path, "nw.dll"), [], Token);
        await _controller.LaunchAsync(TitleId.Steam(AppId), Token);
        if (presented)
        {
            _frames.Present(10);
        }

        End(0);

        Assert.Equal(sentence, _controller.Guess);
    }

    [Fact]
    public async Task TheSentenceStandsBehindTheWordsAboutACrash()
    {
        await RunAsync();
        Lines("wine: Unhandled page fault on read access to 0000000000000000 at address 0000000000001000 (thread 0024), starting debugger...");

        End(0xC0000005);

        Assert.Equal(Sentence, _controller.MayNeedSteamNote);
        var page = new GameEndViewModel(
            TitleId.Steam(AppId), "Orchard", _controller.End!, null, _controller.Notice, () => { },
            guess: _controller.MayNeedSteamNote);
        var crash = page.Text.IndexOf("The game crashed", StringComparison.Ordinal);
        var sentence = page.Text.IndexOf(Sentence, StringComparison.Ordinal);
        Assert.InRange(crash, 0, sentence - 1);
    }

    [Fact]
    public async Task AGameThatRanForAMinuteGetsNoSentence()
    {
        await RunAsync();
        _time.Advance(TimeSpan.FromMinutes(1));

        End(0);

        Assert.Null(_controller.MayNeedSteamNote);
    }

    // A player who reads a message box before they tap it away takes longer than a minute. That counts only where
    // no picture came and the code is not 0.
    [Theory]
    [InlineData(1, 60, false, true)]
    [InlineData(0xC0000135, 299, false, true)]
    [InlineData(1, 300, false, false)]
    [InlineData(1, 60, true, false)]
    [InlineData(0, 60, false, false)]
    public async Task WithoutAPictureAnEndWithAnotherCodeThanZeroIsSoonForFiveMinutes(
        long code, int seconds, bool presented, bool told)
    {
        await RunAsync();
        if (presented)
        {
            _frames.Present(10);
        }

        _time.Advance(TimeSpan.FromSeconds(seconds));

        End(code);

        Assert.Equal(told ? Sentence : null, _controller.MayNeedSteamNote);
    }

    [Fact]
    public async Task AGameThatThePlayerQuitGetsNoSentence()
    {
        await RunAsync();

        _controller.Quit();
        End(0);

        Assert.Null(_controller.MayNeedSteamNote);
    }

    [Fact]
    public async Task AKnownCauseStandsAlone()
    {
        await RunAsync();
        Lines(Library);

        End(0xC0000135);

        Assert.NotNull(_controller.Cause);
        Assert.Null(_controller.MayNeedSteamNote);
    }

    [Fact]
    public async Task ACauseThatIsFoundAfterTheEndTakesTheSentenceAway()
    {
        await RunAsync();
        End(0xC0000135);
        Assert.Equal(Sentence, _controller.MayNeedSteamNote);
        var notes = new List<string?>();
        _controller.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(GameSessionController.Notice))
            {
                notes.Add(_controller.MayNeedSteamNote);
            }
        };

        Lines(Library);

        Assert.Equal([null], notes);
    }

    [Fact]
    public async Task ASessionThatTheHostEndedWithAStatusGetsNoSentence()
    {
        await RunAsync();

        _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 5, 0, 0));
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Null(_controller.MayNeedSteamNote);
    }

    [Theory]
    [InlineData("The program ended before it finished its start, with exit code 0xc0000001.", true)]
    [InlineData(null, false)]
    public async Task AProgramThatNeverRanSaysNothingOfSteam(string? hostMessage, bool ranAndExited)
    {
        await ChosenAsync();
        _session.LaunchFailure = "SystemFailure";
        _session.LaunchFailureMessage = hostMessage;

        await _controller.LaunchAsync(TitleId.Steam(AppId), Token);
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal(ranAndExited ? Sentence : null, _controller.MayNeedSteamNote);
    }

    [Fact]
    public async Task AGameThatStartedAsEveryDirectOneGetsNoSentence()
    {
        await _steam.SetDirectAsync(AppId, _workspace.Compat, _install.Path);
        await _controller.LaunchAsync(TitleId.Steam(AppId), Token);

        End(0);

        Assert.Null(_controller.MayNeedSteamNote);
        Assert.Null(_controller.Guess);
    }

    // S8.6.6: a game without any sign of Steam that started with the program that the player chose. Only
    // where it did not go well may the program be the wrong one.
    [Theory]
    [InlineData(1, 5, false, true)]
    [InlineData(0, 5, false, true)]
    [InlineData(0, 5, true, false)]
    [InlineData(1, 60, false, true)]
    [InlineData(1, 300, false, false)]
    [InlineData(1, 60, true, false)]
    public async Task ACleanGameWithAChosenProgramThatEndedSoonNamesThatChoice(
        long code, int seconds, bool presented, bool told)
    {
        Assert.True(await _workspace.Compat.ChooseProgramAsync(TitleId.Steam(AppId), "bin/Other.exe", Token));
        await _steam.SetDirectAsync(AppId, _workspace.Compat, _install.Path);
        await _controller.LaunchAsync(TitleId.Steam(AppId), Token);
        if (presented)
        {
            _frames.Present(10);
        }

        _time.Advance(TimeSpan.FromSeconds(seconds));

        End(code);

        Assert.Equal(
            told ? "It may be the wrong program. You can choose another one on the game's page." : null, _controller.Guess);
        using (EnglishTexts.Chinese())
        {
            Assert.Equal(told ? "可能是选错了程序，可以在游戏页面换一个试试。" : null, _controller.Guess);
        }
    }

    [Fact]
    public async Task AChosenProgramWithAKnownCauseIsNotCalledTheWrongOne()
    {
        Assert.True(await _workspace.Compat.ChooseProgramAsync(TitleId.Steam(AppId), "bin/Other.exe", Token));
        await _steam.SetDirectAsync(AppId, _workspace.Compat, _install.Path);
        await _controller.LaunchAsync(TitleId.Steam(AppId), Token);
        Lines(Library);

        End(0xC0000135);

        Assert.NotNull(_controller.Cause);
        Assert.Null(_controller.Guess);
    }

    private Task<FakeDownloadsHold> ChosenAsync() => _steam.SetWithoutSteamAsync(AppId, _workspace.Compat, _install.Path);

    private async Task RunAsync()
    {
        await ChosenAsync();
        await _controller.LaunchAsync(TitleId.Steam(AppId), Token);
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
    }

    private void End(long code)
    {
        _host.Raise(new HostEventInfo(SessionEvents.ProcessExited, code, 7, 0));
        _dispatcher.RunPending();
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
    }

    private void Lines(params string[] lines) => _host.RaiseLines([.. lines.Select(line =>
        new HostLogEntry(LogLevel.Warning, 1, HostLogEntry.CapturedPrefix + line, HostLineSource.Runtime))]);
}
