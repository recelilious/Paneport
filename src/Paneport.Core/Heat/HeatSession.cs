// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;

namespace Paneport.Core.Heat;

/// <summary>
/// Which frame rate cap applies in each thermal state for one session, and what the session learns about
/// the game's own rate (docs/design/memory.md section 4). The preset gives the caps; a rate that the
/// game holds by itself raises each of them to it, so that no cap slows the game's action.
/// </summary>
/// <remarks>
/// <para>
/// A title without a limit of its own whose rate is unknown, or known below 60, is given a trial: before
/// a cap below 60 would apply, the caps are lifted for three windows of frames, 30 s of play, once in a
/// session, so that a game that holds 60 by itself can be told from one that our cap holds there, also
/// one that was first recognised in a menu at 30. The trial waits until the game has presented for 30 s,
/// so that loading does not use it up, and until it has ended no cap below 60 applies. Only the frames
/// that the host paced with no cap below 60 count in it: the host keeps the cap of a hot phone for a
/// minute after it has cooled. At critical there is no trial: the preset's cap applies, and the trial
/// stays for later. None runs while a gate measurement does, and there the preset is Balanced and no cap
/// is held at 60.
/// </para>
/// <para>Not thread-safe.</para>
/// </remarks>
public sealed class HeatSession
{
    /// <summary>How long a game presents, in seconds, before a trial starts.</summary>
    public const double PlayBeforeTrialSeconds = 30;

    // The caps below this one wait for the trial, the highest rate that a game can be recognised at.
    private const int TrialFloor = 60;

    private readonly HeatPreset _preset;
    private readonly HeatPoints _custom;
    private readonly bool _hasOwnLimit;
    private readonly OwnRateRecognizer _recognizer = new();
    private double _presented;
    private int _windowsBeforeTrial;

    /// <summary>Starts the session's part.</summary>
    /// <param name="preset">The user's preset.</param>
    /// <param name="custom">The points of Custom.</param>
    /// <param name="hasOwnLimit">
    /// Whether the title has a "Frame rate limit" that applies. It goes before every heat cap, so such a
    /// session learns no rate and has no trial.
    /// </param>
    /// <param name="rememberedRate">The rate that an earlier session recognised, or 0 for none.</param>
    public HeatSession(HeatPreset preset, HeatPoints custom, bool hasOwnLimit, int rememberedRate)
    {
        _preset = preset;
        _custom = custom;
        _hasOwnLimit = hasOwnLimit;
        OwnRate = hasOwnLimit ? 0 : rememberedRate;
    }

    /// <summary>Gets the game's own rate, remembered or recognised, or 0 for none.</summary>
    public int OwnRate { get; private set; }

    /// <summary>Gets where the trial stands.</summary>
    public HeatTrial Trial { get; private set; } = HeatTrial.Waiting;

    /// <summary>Gets the caps that apply now.</summary>
    /// <param name="refreshRate">The screen's refresh rate, in Hz, or 0 when it is not known.</param>
    /// <param name="measuring">Whether a gate measurement runs.</param>
    /// <returns>The caps to give the host.</returns>
    public HeatCaps Caps(double refreshRate, bool measuring)
    {
        var curve = Curve(refreshRate, measuring);
        if (_hasOwnLimit)
        {
            return curve;
        }

        var raised = OwnRate > 0 ? curve.AtLeast(OwnRate, refreshRate) : curve;
        if (OwnRate >= TrialFloor || measuring || Trial == HeatTrial.Done)
        {
            return raised;
        }

        if (Trial == HeatTrial.Running)
        {
            return new HeatCaps(0, 0, 0, raised.Critical);
        }

        return raised.AtLeast(TrialFloor, refreshRate) with { Critical = raised.Critical };
    }

    /// <summary>
    /// Gets whether the game's own rate holds the cap of a thermal state above the preset's.
    /// </summary>
    /// <param name="state">The thermal state.</param>
    /// <param name="refreshRate">The screen's refresh rate, in Hz, or 0 when it is not known.</param>
    /// <param name="measuring">Whether a gate measurement runs.</param>
    public bool IsRaisedByOwnRate(ThermalState state, double refreshRate, bool measuring)
    {
        var preset = Curve(refreshRate, measuring).For(state);
        return OwnRate > 0 && preset > 0 && preset < OwnRate;
    }

    /// <summary>Notes frames that the game presented.</summary>
    /// <param name="frameSeconds">The times that the frames took.</param>
    /// <param name="capInForce">The frame rate cap that was in force, or 0 for none.</param>
    /// <param name="refreshRate">The screen's refresh rate, in Hz, or 0 when it is not known.</param>
    /// <returns>Whether the game's own rate is now higher than it was.</returns>
    public bool Observe(IReadOnlyList<double> frameSeconds, int capInForce, double refreshRate)
    {
        ArgumentNullException.ThrowIfNull(frameSeconds);
        var before = OwnRate;

        // The trial's windows count only while the host has no cap below 60, which it keeps for a minute
        // after a critical phone has cooled.
        var held = Trial == HeatTrial.Running && capInForce > 0 && capInForce < TrialFloor;
        if (held)
        {
            RestartTrialWindows();
        }

        foreach (var seconds in frameSeconds)
        {
            _presented += seconds;
            if (!_hasOwnLimit && !held)
            {
                _recognizer.Add(seconds, capInForce, refreshRate);
            }
        }

        OwnRate = Math.Max(OwnRate, _recognizer.Rate);
        return OwnRate > before;
    }

    /// <summary>Notes that the frames from here on do not follow on the ones before.</summary>
    public void Interrupt() => _recognizer.Interrupt();

    /// <summary>Starts or ends the trial as the thermal state and the play call for.</summary>
    /// <param name="state">The thermal state now, or null when it is not known.</param>
    /// <param name="refreshRate">The screen's refresh rate, in Hz, or 0 when it is not known.</param>
    /// <param name="measuring">Whether a gate measurement runs.</param>
    public void Advance(ThermalState? state, double refreshRate, bool measuring)
    {
        if (Trial == HeatTrial.Running)
        {
            if (OwnRate >= TrialFloor || _recognizer.Windows - _windowsBeforeTrial >= OwnRateRecognizer.SteadyWindows)
            {
                Trial = HeatTrial.Done;
            }
            else if (measuring || state == ThermalState.Critical)
            {
                Trial = HeatTrial.Waiting;
            }

            return;
        }

        if (Trial == HeatTrial.Waiting && !_hasOwnLimit && OwnRate < TrialFloor && !measuring
            && _presented >= PlayBeforeTrialSeconds
            && state is { } now && now != ThermalState.Critical
            && Curve(refreshRate, measuring: false).For(now) is > 0 and < TrialFloor)
        {
            Trial = HeatTrial.Running;
            RestartTrialWindows();
        }
    }

    private void RestartTrialWindows()
    {
        _recognizer.Restart();
        _windowsBeforeTrial = _recognizer.Windows;
    }

    private HeatCaps Curve(double refreshRate, bool measuring) =>
        HeatCurve.CapsFor(measuring ? HeatPreset.Balanced : _preset, _custom, refreshRate);
}

/// <summary>Where the trial of a session stands, in which the caps are lifted to learn the game's own rate.</summary>
public enum HeatTrial
{
    /// <summary>No trial has run to its end.</summary>
    Waiting,

    /// <summary>The caps are lifted now.</summary>
    Running,

    /// <summary>The session has had its trial.</summary>
    Done,
}
