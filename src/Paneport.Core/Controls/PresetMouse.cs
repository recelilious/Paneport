// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>What touches on the picture do as the mouse.</summary>
public sealed record PresetMouse
{
    /// <summary>Gets how a finger moves the mouse.</summary>
    public MouseMovement Movement { get; init; }

    /// <summary>Gets how a finger clicks. Not every way fits every <see cref="Movement"/>.</summary>
    public MouseClicks Clicks { get; init; }

    /// <summary>
    /// Gets whether a finger that stays clicks the right button in place of holding the left one, with
    /// <see cref="MouseClicks.TapAndHold"/>.
    /// </summary>
    public bool LongPressClicksRight { get; init; }

    /// <summary>
    /// Gets whether the pointer stands a little above the finger, which would hide it, with
    /// <see cref="MouseMovement.Direct"/>.
    /// </summary>
    public bool PointerAboveFinger { get; init; }

    /// <summary>
    /// Gets how far the mouse goes for the same way of the finger, except with <see cref="MouseMovement.Direct"/>.
    /// </summary>
    public int Speed { get; init; } = 50;

    /// <summary>Gets whether a fast finger goes further, with <see cref="MouseMovement.Trackpad"/>.</summary>
    public bool FastGoesFurther { get; init; } = true;

    /// <summary>Gets whether the wheel moves the page with the finger, and not against it.</summary>
    public bool WheelFollowsFinger { get; init; } = true;

    // Whether two fingers that slide on the picture turn the wheel.
    internal bool TurnsWheelWithTwo =>
        Movement is MouseMovement.Direct or MouseMovement.Trackpad && Clicks != MouseClicks.ControlsOnly;

    // A finger that points cannot say with its half of the screen which button it means, and while it turns the
    // view the other thumb is on the screen as well.
    internal bool ClicksFit => Movement switch
    {
        MouseMovement.Direct => Clicks is MouseClicks.TapAndHold or MouseClicks.Fingers or MouseClicks.ControlsOnly,
        MouseMovement.Trackpad => Enum.IsDefined(Clicks),
        MouseMovement.Look => Clicks is MouseClicks.TapAndHold or MouseClicks.ControlsOnly,
        MouseMovement.Off => Clicks is MouseClicks.ControlsOnly,
        _ => false,
    };

    // The ways to click that fit a movement, in the order of the enum.
    internal static IReadOnlyList<MouseClicks> ClicksFor(MouseMovement movement) =>
    [
        .. Enum.GetValues<MouseClicks>()
            .Where(clicks => new PresetMouse { Movement = movement, Clicks = clicks }.ClicksFit),
    ];

    // Moves the finger another way, and keeps how it clicks where that still fits.
    internal PresetMouse With(MouseMovement movement)
    {
        var next = this with { Movement = movement };
        return next.ClicksFit ? next : next with
        {
            Clicks = movement switch
            {
                MouseMovement.Direct => MouseClicks.TapAndHold,
                MouseMovement.Trackpad => MouseClicks.Fingers,
                _ => MouseClicks.ControlsOnly,
            },
        };
    }
}
