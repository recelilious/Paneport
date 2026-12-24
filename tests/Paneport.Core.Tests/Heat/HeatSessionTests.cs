// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Heat;
using Paneport.Core.Hosting;
using Xunit;

namespace Paneport.Core.Tests.Heat;

// A session on made-up times, on a screen of 120 Hz under Balanced unless said otherwise. The frames go
// in half a second at a time, as the session monitor reads them, under the cap that the host paces to,
// and the trial is advanced after each. The host takes the session's caps and, as its governor does,
// answers a hotter state at once and a cooler one after a minute.
public sealed class HeatSessionTests
{
    private HeatSession _session = new(HeatPreset.Balanced, HeatPoints.Default, hasOwnLimit: false, rememberedRate: 0);
    private ThermalState _state = ThermalState.Nominal;
    private double _refresh = 120;
    private bool _measuring;
    private double _frameDebt;
    private ThermalState _hostState = ThermalState.Nominal;
    private double _cooler;
    private ThermalState _hottestSince;

    private HeatCaps Caps => _session.Caps(_refresh, _measuring);

    [Fact]
    public void ThreeSteadyWindowsMakeTheGamesOwnRate()
    {
        Play(60, 29);
        Assert.Equal(0, _session.OwnRate);

        Play(60, 2);

        Assert.Equal(60, _session.OwnRate);
        Assert.Equal(new HeatCaps(80, 60, 60, 60), Caps);
    }

    [Theory]
    [InlineData(24)]
    [InlineData(25)]
    [InlineData(30)]
    [InlineData(50)]
    [InlineData(60)]
    public void EachOfTheFiveRatesIsRecognised(int rate)
    {
        Play(rate, 40);

        Assert.Equal(rate, _session.OwnRate);
    }

    [Theory]
    [InlineData(45)]
    [InlineData(58)]
    [InlineData(61)]
    [InlineData(90)]
    public void AnotherRateIsNone(double rate)
    {
        Play(rate, 60);

        Assert.Equal(0, _session.OwnRate);
    }

    // One frame in twelve takes twice the time: the mean is off and so are too many frames.
    [Fact]
    public void AnUnsteadyRateIsNone()
    {
        var recognizer = new OwnRateRecognizer();
        for (var frame = 0; frame < 6000; frame++)
        {
            recognizer.Add(frame % 12 == 0 ? 1.0 / 30 : 1.0 / 60, 0, 120);
        }

        Assert.Equal(0, recognizer.Rate);
    }

    // The mean is 60 and every frame is 4 ms off.
    [Fact]
    public void AMeanAloneIsNotEnough()
    {
        var recognizer = new OwnRateRecognizer();
        for (var frame = 0; frame < 6000; frame++)
        {
            recognizer.Add((1.0 / 60) + (frame % 2 == 0 ? 0.004 : -0.004), 0, 120);
        }

        Assert.Equal(0, recognizer.Rate);
    }

    [Fact]
    public void ACutsceneAt30DoesNotLowerAGameAt60()
    {
        Play(60, 40);
        Play(30, 60);

        Assert.Equal(60, _session.OwnRate);
    }

    [Fact]
    public void ACutsceneAt30BeforeTheGameGivesWayToIts60()
    {
        Play(30, 40);
        Assert.Equal(30, _session.OwnRate);

        Play(60, 40);

        Assert.Equal(60, _session.OwnRate);
    }

    // Paneport's own cap of 30, which the game runs into, is never taken for the game's rate.
    [Fact]
    public void OurOwnCapIsNeverTakenForTheGamesRate()
    {
        var recognizer = new OwnRateRecognizer();
        for (var frame = 0; frame < 3000; frame++)
        {
            recognizer.Add(1.0 / 30, 30, 120);
        }

        Assert.Equal(0, recognizer.Rate);
    }

    // The screen paces a game that runs at its rate.
    [Fact]
    public void TheScreensRateIsNoOwnRate()
    {
        _refresh = 60;

        Play(60, 60);

        Assert.Equal(0, _session.OwnRate);
    }

    // The frames of a window that a trip out of the app cuts short are dropped; the windows before count.
    [Fact]
    public void ATripOutOfTheAppCutsOnlyTheOpenWindow()
    {
        Play(60, 25);
        _session.Interrupt();
        Play(60, 6);
        Assert.Equal(0, _session.OwnRate);

        Play(60, 5);

        Assert.Equal(60, _session.OwnRate);
    }

    // Loading stutters. The trial waits for 30 s of presents, so that it does not use them up, and until
    // it has ended no cap below 60 applies.
    [Fact]
    public void LoadingAtTheStartDoesNotUseUpTheTrial()
    {
        _state = ThermalState.Serious;
        Assert.Equal(new HeatCaps(80, 60, 60, 30), Caps);

        Play(7, 29);
        Assert.Equal(HeatTrial.Waiting, _session.Trial);
        Assert.Equal(new HeatCaps(80, 60, 60, 30), Caps);

        Play(60, 2);

        Assert.Equal(HeatTrial.Running, _session.Trial);
        Assert.Equal(new HeatCaps(0, 0, 0, 30), Caps);
    }

    // A game that holds 60 by itself, first started on a warm phone: in the fair state our cap of 60
    // hides its rate, and the trial before the cap of 40 finds it.
    [Fact]
    public void AWarmFirstStartFindsAGameAt60()
    {
        _state = ThermalState.Fair;
        Play(60, 60);
        Assert.Equal(0, _session.OwnRate);
        Assert.Equal(HeatTrial.Waiting, _session.Trial);

        _state = ThermalState.Serious;
        Play(60, 33);

        Assert.Equal(60, _session.OwnRate);
        Assert.Equal(HeatTrial.Done, _session.Trial);
        Assert.Equal(new HeatCaps(80, 60, 60, 60), Caps);
    }

    // A game that runs at 90 has no rate to recognise, and the preset's caps apply after the trial.
    [Fact]
    public void AWarmFirstStartLeavesAGameAt90ToThePreset()
    {
        _state = ThermalState.Serious;
        Play(60, 31);
        Assert.Equal(HeatTrial.Running, _session.Trial);

        Play(90, 33);

        Assert.Equal(0, _session.OwnRate);
        Assert.Equal(HeatTrial.Done, _session.Trial);
        Assert.Equal(new HeatCaps(80, 60, 40, 30), Caps);

        // Once in a session.
        Play(90, 60);
        Assert.Equal(HeatTrial.Done, _session.Trial);
    }

    [Fact]
    public void ARememberedRateNeedsNoTrialAndHoldsTheCapsUp()
    {
        _session = new HeatSession(HeatPreset.Saving, HeatPoints.Default, hasOwnLimit: false, rememberedRate: 60);
        _state = ThermalState.Serious;

        Assert.Equal(new HeatCaps(60, 60, 60, 60), Caps);
        Assert.True(_session.IsRaisedByOwnRate(_state, _refresh, measuring: false));
        Assert.False(_session.IsRaisedByOwnRate(ThermalState.Nominal, _refresh, measuring: false));

        Play(60, 90);
        Assert.Equal(HeatTrial.Waiting, _session.Trial);
    }

    // No cap stays no cap, and a cap that reaches the screen's rate is none. A rate below 60 holds the
    // caps at 60 until the trial, which on a screen of 60 Hz is no cap.
    [Theory]
    [InlineData(HeatPreset.Performance, 120.0, 30, 0, 80, 60, 40)]
    [InlineData(HeatPreset.Balanced, 60.0, 60, 0, 0, 0, 0)]
    [InlineData(HeatPreset.Balanced, 60.0, 50, 0, 0, 0, 50)]
    public void ARaisedCapThatMeantNoCapStillDoes(
        HeatPreset preset, double refresh, int rate, int nominal, int fair, int serious, int critical)
    {
        _session = new HeatSession(preset, HeatPoints.Default, hasOwnLimit: false, rememberedRate: rate);
        _refresh = refresh;

        Assert.Equal(new HeatCaps(nominal, fair, serious, critical), Caps);
    }

    [Fact]
    public void ATitleWithItsOwnLimitLearnsNothingAndHasNoTrial()
    {
        _session = new HeatSession(HeatPreset.Balanced, HeatPoints.Default, hasOwnLimit: true, rememberedRate: 60);
        _state = ThermalState.Serious;

        Play(60, 90);

        Assert.Equal(0, _session.OwnRate);
        Assert.Equal(HeatTrial.Waiting, _session.Trial);
        Assert.Equal(new HeatCaps(80, 60, 40, 30), Caps);
    }

    // At critical there is no trial, and it stays for later.
    [Fact]
    public void ACriticalPhoneHasNoTrialYet()
    {
        _state = ThermalState.Critical;
        Play(60, 90);
        Assert.Equal(HeatTrial.Waiting, _session.Trial);

        _state = ThermalState.Serious;
        Play(60, 1);
        Assert.Equal(HeatTrial.Running, _session.Trial);

        _state = ThermalState.Critical;
        Play(60, 1);
        Assert.Equal(HeatTrial.Waiting, _session.Trial);
        Assert.Equal(30, Caps.Critical);

        _state = ThermalState.Serious;
        Play(60, 95);
        Assert.Equal(HeatTrial.Done, _session.Trial);
        Assert.Equal(60, _session.OwnRate);
    }

    // The host keeps the cap of the critical state for a minute after the phone has cooled, and the
    // trial's windows count only once that cap is gone.
    [Fact]
    public void ATrialRightAfterCriticalWaitsForTheHostsCapToGo()
    {
        _state = ThermalState.Critical;
        Play(60, 40);
        _state = ThermalState.Serious;

        Play(60, 55);
        Assert.Equal(HeatTrial.Running, _session.Trial);
        Assert.Equal(0, _session.OwnRate);

        Play(60, 40);

        Assert.Equal(HeatTrial.Done, _session.Trial);
        Assert.Equal(60, _session.OwnRate);
    }

    // A menu at 30, held long enough to be recognised, does not hide the game's 60.
    [Theory]
    [InlineData(HeatPreset.Balanced)]
    [InlineData(HeatPreset.Saving)]
    public void AMenuAt30DoesNotHideTheGames60(HeatPreset preset)
    {
        _session = new HeatSession(preset, HeatPoints.Default, hasOwnLimit: false, rememberedRate: 0);
        Play(30, 40);
        Assert.Equal(30, _session.OwnRate);

        _state = ThermalState.Fair;
        Play(60, 60);
        _state = ThermalState.Serious;
        Play(60, 40);

        Assert.Equal(60, _session.OwnRate);
        Assert.Equal(HeatTrial.Done, _session.Trial);
        Assert.Equal(60, Caps.Serious);
    }

    [Theory]
    [InlineData(HeatPreset.Balanced, 40)]
    [InlineData(HeatPreset.Saving, 30)]
    public void AGameAt30StaysAt30AfterItsTrial(HeatPreset preset, int serious)
    {
        _session = new HeatSession(preset, HeatPoints.Default, hasOwnLimit: false, rememberedRate: 30);
        _state = ThermalState.Serious;
        Assert.Equal(60, Caps.Serious);

        Play(30, 70);

        Assert.Equal(HeatTrial.Done, _session.Trial);
        Assert.Equal(30, _session.OwnRate);
        Assert.Equal(serious, Caps.Serious);
    }

    // A remembered rate below 60 has the trial too, and what it finds replaces the rate.
    [Fact]
    public void ARememberedRateBelow60GivesWayToAHigherOne()
    {
        _session = new HeatSession(HeatPreset.Saving, HeatPoints.Default, hasOwnLimit: false, rememberedRate: 30);
        _state = ThermalState.Fair;

        Play(60, 70);

        Assert.Equal(60, _session.OwnRate);
        Assert.Equal(HeatTrial.Done, _session.Trial);
    }

    // A measurement runs under Balanced with the own rate, without a trial and without the hold at 60.
    [Fact]
    public void AMeasurementHasBalancedAndNoTrial()
    {
        _session = new HeatSession(HeatPreset.Performance, HeatPoints.Default, hasOwnLimit: false, rememberedRate: 0);
        _state = ThermalState.Critical;
        Play(90, 40);
        _state = ThermalState.Serious;
        _measuring = true;

        Play(90, 40);

        Assert.Equal(HeatTrial.Waiting, _session.Trial);
        Assert.Equal(new HeatCaps(80, 60, 40, 30), Caps);
    }

    [Fact]
    public void AMeasurementEndsARunningTrialWhichStaysForLater()
    {
        _state = ThermalState.Serious;
        Play(60, 31);
        Assert.Equal(HeatTrial.Running, _session.Trial);

        _measuring = true;
        Play(60, 1);

        Assert.Equal(HeatTrial.Waiting, _session.Trial);
        Assert.Equal(new HeatCaps(80, 60, 40, 30), Caps);
        _measuring = false;
        Play(60, 1);
        Assert.Equal(HeatTrial.Running, _session.Trial);
    }

    // Frames at a rate for a time, under the cap that the session asks of the host, which the game never
    // runs above.
    private void Play(double rate, double seconds)
    {
        for (var half = 0; half < seconds * 2; half++)
        {
            var cap = Caps.For(HostState(0.5));
            var paced = cap > 0 ? Math.Min(rate, cap) : rate;
            _frameDebt += paced / 2;
            var frames = new double[(int)_frameDebt];
            _frameDebt -= frames.Length;
            Array.Fill(frames, 1 / paced);
            _session.Observe(frames, cap, _refresh);
            _session.Advance(_state, _refresh, _measuring);
        }
    }

    // The state whose cap the host paces to, as thermal_limit.c answers it.
    private ThermalState HostState(double seconds)
    {
        if (_state >= _hostState)
        {
            _hostState = _state;
            _cooler = 0;
            return _hostState;
        }

        _hottestSince = _cooler == 0 || _state > _hottestSince ? _state : _hottestSince;
        _cooler += seconds;
        if (_cooler >= 60)
        {
            _hostState = _hottestSince;
            _cooler = 0;
        }

        return _hostState;
    }
}
