// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// The conversion of a controller's reading to XInput's units (docs/design/input.md section 2).
/// It adds no dead zone, because games apply their own.
/// </summary>
public static class PadMapping
{
    /// <summary>Converts a reading.</summary>
    /// <param name="reading">What the controller reports.</param>
    /// <returns>The state to submit.</returns>
    public static PadState ToState(PadReading reading)
    {
        var buttons = PadButtons.None;
        buttons |= reading.DPadUp ? PadButtons.DPadUp : 0;
        buttons |= reading.DPadDown ? PadButtons.DPadDown : 0;
        buttons |= reading.DPadLeft ? PadButtons.DPadLeft : 0;
        buttons |= reading.DPadRight ? PadButtons.DPadRight : 0;
        buttons |= reading.Menu ? PadButtons.Menu : 0;
        buttons |= reading.View ? PadButtons.View : 0;
        buttons |= reading.LeftThumb ? PadButtons.LeftThumb : 0;
        buttons |= reading.RightThumb ? PadButtons.RightThumb : 0;
        buttons |= reading.LeftShoulder ? PadButtons.LeftShoulder : 0;
        buttons |= reading.RightShoulder ? PadButtons.RightShoulder : 0;
        buttons |= reading.A ? PadButtons.A : 0;
        buttons |= reading.B ? PadButtons.B : 0;
        buttons |= reading.X ? PadButtons.X : 0;
        buttons |= reading.Y ? PadButtons.Y : 0;
        return new PadState(
            buttons,
            ToTrigger(reading.LeftTrigger),
            ToTrigger(reading.RightTrigger),
            ToAxis(reading.LeftX),
            ToAxis(reading.LeftY),
            ToAxis(reading.RightX),
            ToAxis(reading.RightY));
    }

    /// <summary>Converts a stick's axis: clamped to -1 to 1, and 0 for a value that is no number.</summary>
    /// <param name="value">The axis.</param>
    /// <returns>The value from -32767 to 32767, rounded away from zero at halves.</returns>
    public static short ToAxis(float value)
    {
        if (float.IsNaN(value))
        {
            return 0;
        }

        var clamped = Math.Clamp(value, -1f, 1f);
        return (short)MathF.Round(clamped * short.MaxValue, MidpointRounding.AwayFromZero);
    }

    /// <summary>Converts a trigger: clamped to 0 to 1, and 0 for a value that is no number.</summary>
    /// <param name="value">The trigger.</param>
    /// <returns>The value from 0 to 255, rounded away from zero at halves.</returns>
    public static byte ToTrigger(float value)
    {
        if (float.IsNaN(value))
        {
            return 0;
        }

        var clamped = Math.Clamp(value, 0f, 1f);
        return (byte)MathF.Round(clamped * byte.MaxValue, MidpointRounding.AwayFromZero);
    }
}
