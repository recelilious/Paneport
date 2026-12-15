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
