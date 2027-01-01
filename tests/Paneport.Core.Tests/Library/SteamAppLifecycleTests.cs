// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Library;

// S7.1.4 and S7.1.9: the start of the Steam library at launch and the app's trips to and from the
// background.
public sealed class SteamAppLifecycleTests
{
    private readonly FakeSteamLibrary _library = new();
    private readonly FakeSteamService _service = new();
    private readonly RecordingLog _log = new();
    private int _returns;

    private SteamAppLifecycle Make(bool withLibrary = true) =>
        new(withLibrary ? _library : null, _service, () => _returns++, _log);

    [Fact]
    public async Task TheStartTellsTheForegroundFirstThenStartsTheLibraryThenResumes()
    {
        var order = new List<string>();
        _library.OnStart = () => order.Add("start");
        _service.ResumeGate = null;
        _library.OnForeground = isForeground => order.Add(isForeground ? "foreground" : "background");

        await Make().StartAsync();

        Assert.Equal(["foreground", "start"], order);
        Assert.Equal(1, _service.ResumeCalls);
    }

    [Fact]
    public async Task TheLibraryStartsOnlyWhenWhatHasToComeBeforeItIsOver()
    {
        var before = new TaskCompletionSource();
        var starts = 0;
        _library.OnStart = () => starts++;
        var start = new SteamAppLifecycle(_library, _service, () => _returns++, _log, () => before.Task).StartAsync();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal((0, 0), (starts, _service.ResumeCalls));

        before.SetResult();
        await start;

        Assert.Equal((1, 1), (starts, _service.ResumeCalls));
    }

    [Fact]
    public async Task AFailingLibraryStartIsLoggedByTypeAndTheSignInStillResumes()
    {
        _library.Failure = new InvalidOperationException("a secret path");

        await Make().StartAsync();

        Assert.Equal(1, _service.ResumeCalls);
        Assert.Contains(_log.Lines, line => line.Message.Contains("InvalidOperationException", StringComparison.Ordinal));
        Assert.DoesNotContain(_log.Lines, line => line.Message.Contains("secret", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AStartWithoutALibraryOnlyResumes()
    {
        await Make(withLibrary: false).StartAsync();

        Assert.Equal(1, _service.ResumeCalls);
    }

    [Fact]
    public async Task TheTimeOfTheResumeAtTheStartIsKeptAndLogged()
    {
        var result = new SignInResult(SignInOutcome.LoggedOn, TimeSpan.FromSeconds(5.46), TimeSpan.Zero, null);
        _service.ResumeResult = result;
        var lifecycle = Make();
        Assert.False(lifecycle.ResumedAtStart.IsCompleted);

        await lifecycle.StartAsync();

        Assert.Same(result, await lifecycle.ResumedAtStart);
        Assert.Contains(_log.Lines, line => line.Message == "The saved sign-in at the start ended with LoggedOn after 5.5 s.");
    }

    [Fact]
    public async Task AStartWithNothingSavedLogsNoTime()
    {
        var lifecycle = Make();

        await lifecycle.StartAsync();

        Assert.Equal(SignInOutcome.NothingSaved, (await lifecycle.ResumedAtStart)!.Outcome);
        Assert.Empty(_log.Lines);
    }

    [Fact]
    public async Task AResumeThatThrowsLeavesNoTimeAndIsLoggedByType()
    {
        _service.ResumeGate = new TaskCompletionSource();
        _service.ResumeGate.SetException(new InvalidOperationException("a secret path"));
        var lifecycle = Make();

        await lifecycle.StartAsync();

        Assert.Null(await lifecycle.ResumedAtStart);
        Assert.Equal(
            "Resuming the saved sign-in failed with InvalidOperationException.", Assert.Single(_log.Lines).Message);
    }

    [Fact]
    public void TheFirstForegroundIsNoReturnAndTheSecondIs()
    {
        var lifecycle = Make();

        lifecycle.EnteredForeground();
        Assert.Equal(0, _returns);

        lifecycle.EnteredBackground();
        lifecycle.EnteredForeground();

        Assert.Equal(1, _returns);
        Assert.Equal([true, false, true], _library.ForegroundCalls);
    }

    [Fact]
    public void AReturnWhileTheBackgroundTaskKeptTheSessionUpLeavesTheConnectionAlone()
    {
        var lifecycle = Make();
        lifecycle.EnteredForeground();
        lifecycle.EnteredBackground();
        _library.KeptRunning = true;
        _service.Status = SteamSessionStatus.Initial with { State = SteamSessionState.LoggedOn };

        lifecycle.EnteredForeground();

        Assert.Equal(0, _returns);
        Assert.Equal([true, false, true], _library.ForegroundCalls);
    }

    [Theory]
    [InlineData(false, SteamSessionState.LoggedOn)]
    [InlineData(true, SteamSessionState.Reconnecting)]
    [InlineData(true, SteamSessionState.Offline)]
    public void AReturnAfterASuspensionOrWithoutASessionConnectsAgain(bool keptRunning, SteamSessionState state)
    {
        var lifecycle = Make();
        lifecycle.EnteredForeground();
        lifecycle.EnteredBackground();
        _library.KeptRunning = keptRunning;
        _service.Status = SteamSessionStatus.Initial with { State = state };

        lifecycle.EnteredForeground();

        Assert.Equal(1, _returns);
    }

    // S8.6.6: a logon reads the library and the covers again, which would take time from a game.
    [Fact]
    public void AChangeOfTheNetworkDuringAGameCountsOnceAfterIt()
    {
        var (told, runs) = (0, false);
        var lifecycle = new SteamAppLifecycle(_library, _service, () => _returns++, _log)
        {
            TellOfNetworkChange = () => told++,
            GameRuns = () => runs,
        };

        lifecycle.GameChanged();
        Assert.Equal(0, told);
        lifecycle.NetworkChanged();
        Assert.Equal((1, 0), (told, _returns));

        runs = true;
        lifecycle.GameChanged();
        lifecycle.NetworkChanged();
        lifecycle.NetworkChanged();
        lifecycle.GameChanged();
        Assert.Equal(1, told);

        runs = false;
        lifecycle.GameChanged();
        lifecycle.GameChanged();
        Assert.Equal(2, told);
        lifecycle.NetworkChanged();
        Assert.Equal(3, told);
    }

    // The network watch calls it from the system's callback. A head without a watch or without games gives neither part.
    [Fact]
    public void AnAnswerToAChangeOfTheNetworkThatFailsNeverReachesTheCaller()
    {
        Make().NetworkChanged();
        Assert.Empty(_log.Lines);

        new SteamAppLifecycle(_library, _service, () => _returns++, _log)
        {
            TellOfNetworkChange = () => throw new InvalidOperationException("a secret path"),
        }.NetworkChanged();

        var line = Assert.Single(_log.Lines).Message;
        Assert.Contains("InvalidOperationException", line, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", line, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailingLibraryNeverReachesTheCaller()
    {
        _library.ForegroundFailure = new InvalidOperationException("x");
        var lifecycle = Make();

        lifecycle.EnteredForeground();
        lifecycle.EnteredBackground();

        Assert.Equal(2, _log.Lines.Count(line => line.Message.Contains("InvalidOperationException", StringComparison.Ordinal)));
    }
}
