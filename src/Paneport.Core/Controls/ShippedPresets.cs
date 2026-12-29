// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using Paneport.Core.Input;

namespace Paneport.Core.Controls;

/// <summary>
/// The presets that the app ships. They never change on the device: a change of one is stored as a preset of the
/// user's own (C-0008 section 7).
/// </summary>
/// <remarks>
/// The names stand in compatibility files, so one that was released stays. A preset is made when it is asked for,
/// because its words follow the language of the app.
/// </remarks>
public static class ShippedPresets
{
    /// <summary>The gamepad over the whole picture.</summary>
    public const string FullScreen = "full-screen";

    /// <summary>The gamepad beside a smaller picture.</summary>
    public const string BesidePicture = "beside-picture";

    /// <summary>The buttons of a gamepad that send the keyboard and the mouse.</summary>
    public const string ToKeyboardMouse = "to-keyboard-mouse";

    /// <summary>The pointer goes where the finger taps.</summary>
    public const string Direct = "direct";

    /// <summary>The picture is a trackpad, and the number of fingers says which button clicks.</summary>
    public const string Trackpad = "trackpad";

    /// <summary>The picture is a trackpad, and the half of the screen says which button clicks.</summary>
    public const string Halves = "halves";

    /// <summary>Keys and mouse buttons for a shooter, with a finger that turns the view.</summary>
    public const string Shooter = "shooter";

    private const int Escape = 0x29;
    private const int LeftControl = 0xe0;

    /// <summary>Gets all names, those of the kind <see cref="ControlPresetKind.Gamepad"/> first.</summary>
    public static IReadOnlyList<string> Names { get; } =
        [FullScreen, BesidePicture, ToKeyboardMouse, Direct, Trackpad, Halves, Shooter];

    /// <summary>Names the preset that a title uses where nothing else is set, or nothing else can be read.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The name.</returns>
    public static string FallbackOf(ControlPresetKind kind) =>
        kind == ControlPresetKind.Gamepad ? FullScreen : Direct;

    /// <summary>Makes a preset by its name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The preset in the language of the app, or null when none has the name.</returns>
    public static ControlPreset? Find(string name) => name switch
    {
        FullScreen => new ControlPreset(ControlPresetTexts.FullScreen, ControlPresetKind.Gamepad)
        {
            Mouse = new PresetMouse { LongPressClicksRight = true },
            Controls = GamepadOverPicture(),
        },
        BesidePicture => new ControlPreset(ControlPresetTexts.BesidePicture, ControlPresetKind.Gamepad)
        {
            Picture = new PresetPicture { IsBesideControls = true },
            Mouse = new PresetMouse { LongPressClicksRight = true },
            Controls = GamepadBesidePicture(),
        },
        ToKeyboardMouse => new ControlPreset(ControlPresetTexts.ToKeyboardMouse, ControlPresetKind.Gamepad)
        {
            Mouse = new PresetMouse { Movement = MouseMovement.Trackpad, Clicks = MouseClicks.Fingers },
            Controls =
            [
                .. GamepadOverPicture().Select(control => control with { Action = KeyOrMouseFor(control.Face) }),
            ],
        },
        Direct => new ControlPreset(ControlPresetTexts.Direct, ControlPresetKind.KeyboardMouse)
        {
            Controls =
            [
                .. EscapeAndTab(),
                Key(UsKeyboard.LeftShift, ControlAnchor.BottomLeft, 34, 92),
                Key(LeftControl, ControlAnchor.BottomLeft, 34, 36),
                Key(KeyOf(' '), ControlAnchor.BottomLeft, 126, 36),
                Mouse(MousePart.Right, ControlAnchor.BottomRight, 40, 160),
                Mouse(MousePart.Middle, ControlAnchor.BottomRight, 40, 98),
                Wheel(108, 126),
                Keyboard(40),
            ],
        },
        Trackpad => new ControlPreset(ControlPresetTexts.Trackpad, ControlPresetKind.KeyboardMouse)
        {
            Mouse = new PresetMouse { Movement = MouseMovement.Trackpad, Clicks = MouseClicks.Fingers },
            Controls = [.. EscapeAndTab(), Keyboard(40)],
        },
        Halves => new ControlPreset(ControlPresetTexts.Halves, ControlPresetKind.KeyboardMouse)
        {
            Mouse = new PresetMouse { Movement = MouseMovement.Trackpad, Clicks = MouseClicks.Halves },
            Controls = [.. EscapeAndTab(), Keyboard(40)],
        },
        Shooter => new ControlPreset(ControlPresetTexts.Shooter, ControlPresetKind.KeyboardMouse)
        {
            Mouse = new PresetMouse { Movement = MouseMovement.Look, Clicks = MouseClicks.ControlsOnly },
            Controls = KeysOfAShooter(),
            Macros = [SwapAndBack()],
        },
        _ => null,
    };

    // The places count from the safe area, as those of every preset. The place of the menu's button stays free: the
    // upper right corner, or the middle of the upper edge above a smaller picture.
    private static IReadOnlyList<PresetControl> GamepadOverPicture() =>
    [
        Pad(ControlFace.LeftStick, ControlAnchor.BottomLeft, 82, 112),
        Pad(ControlFace.DPad, ControlAnchor.BottomLeft, 222, 62),
        Pad(ControlFace.LeftTrigger, ControlAnchor.TopLeft, 42, 88),
        Pad(ControlFace.LeftShoulder, ControlAnchor.TopLeft, 130, 88),
        Pad(ControlFace.LeftThumb, ControlAnchor.BottomLeft, 184, 172),
        Pad(ControlFace.RightStick, ControlAnchor.BottomRight, 232, 66),
        Pad(ControlFace.A, ControlAnchor.BottomRight, 84, 72),
        Pad(ControlFace.B, ControlAnchor.BottomRight, 34, 122),
        Pad(ControlFace.X, ControlAnchor.BottomRight, 134, 122),
        Pad(ControlFace.Y, ControlAnchor.BottomRight, 84, 172),
        Pad(ControlFace.RightTrigger, ControlAnchor.TopRight, 42, 88),
        Pad(ControlFace.RightShoulder, ControlAnchor.TopRight, 130, 88),
        Pad(ControlFace.RightThumb, ControlAnchor.BottomRight, 196, 172),
        Pad(ControlFace.View, ControlAnchor.BottomMiddle, -40, 16),
        Pad(ControlFace.Menu, ControlAnchor.BottomMiddle, 40, 16),
    ];

    private static IReadOnlyList<PresetControl> GamepadBesidePicture() =>
    [
        Pad(ControlFace.LeftTrigger, ControlAnchor.TopLeft, 42, 28),
        Pad(ControlFace.LeftShoulder, ControlAnchor.TopLeft, 130, 28),
        Pad(ControlFace.RightShoulder, ControlAnchor.TopRight, 130, 28),
        Pad(ControlFace.RightTrigger, ControlAnchor.TopRight, 42, 28),
        Pad(ControlFace.View, ControlAnchor.TopMiddle, -72, 28),
        Pad(ControlFace.Menu, ControlAnchor.TopMiddle, 72, 28),
        Pad(ControlFace.DPad, ControlAnchor.TopLeft, 18, 122, 86),
        Pad(ControlFace.LeftStick, ControlAnchor.BottomLeft, 22, 66, 84),
        Pad(ControlFace.LeftThumb, ControlAnchor.BottomLeft, 62, 150, 90),
        Pad(ControlFace.RightStick, ControlAnchor.BottomRight, 10, 66, 84),
        Pad(ControlFace.RightThumb, ControlAnchor.BottomRight, 58, 150, 90),
        Pad(ControlFace.A, ControlAnchor.TopRight, 10, 161, 86),
        Pad(ControlFace.B, ControlAnchor.TopRight, -29, 122, 86),
        Pad(ControlFace.X, ControlAnchor.TopRight, 49, 122, 86),
        Pad(ControlFace.Y, ControlAnchor.TopRight, 10, 83, 86),
    ];

    private static IReadOnlyList<PresetControl> KeysOfAShooter() =>
    [
        new(ControlFace.Stick, ControlAnchor.BottomLeft, 86, 112, ControlAction.Directions(DirectionKeys.Wasd))
        {
            EdgeAction = ControlAction.Key(UsKeyboard.LeftShift),
        },
        .. EscapeAndTab(),
        Key(KeyOf('1'), ControlAnchor.TopMiddle, -54, 34),
        Key(KeyOf('2'), ControlAnchor.TopMiddle, 0, 34),
        Key(KeyOf('3'), ControlAnchor.TopMiddle, 54, 34),
        Mouse(MousePart.Left, ControlAnchor.BottomRight, 74, 122) with { Size = 150, Label = ControlPresetTexts.Fire },
        Mouse(MousePart.Right, ControlAnchor.BottomRight, 160, 160) with { Label = ControlPresetTexts.Aim },
        Key(KeyOf('r'), ControlAnchor.BottomRight, 160, 92) with { Label = ControlPresetTexts.Reload },
        Key(KeyOf(' '), ControlAnchor.BottomRight, 58, 36) with { Label = ControlPresetTexts.Jump },
        Key(LeftControl, ControlAnchor.BottomRight, 150, 36) with { Label = ControlPresetTexts.Crouch },
        Key(KeyOf('e'), ControlAnchor.BottomRight, 34, 206) with { Label = ControlPresetTexts.Use },
        Key(KeyOf('g'), ControlAnchor.BottomRight, 98, 214) with { Label = ControlPresetTexts.Grenade },
        Wheel(226, 126),
        new(ControlFace.Blank, ControlAnchor.BottomLeft, 196, 40, ControlAction.Macro(0))
        {
            Label = ControlPresetTexts.Swap,
        },
        Keyboard(226),
    ];

    // Changes to the last weapon and back.
    private static ControlMacro SwapAndBack()
    {
        var lastWeapon = MacroStep.Tap(ControlAction.Key(KeyOf('q')));
        return new ControlMacro(ControlPresetTexts.Swap, MacroPlay.Once, [lastWeapon, MacroStep.Wait(60), lastWeapon]);
    }

    private static ControlAction KeyOrMouseFor(ControlFace face) => face switch
    {
        ControlFace.LeftStick => ControlAction.Directions(DirectionKeys.Wasd),
        ControlFace.RightStick => ControlAction.Mouse(MousePart.Move),
        ControlFace.DPad => ControlAction.Directions(DirectionKeys.Digits),
        ControlFace.A => ControlAction.Key(KeyOf(' ')),
        ControlFace.B => ControlAction.Key(LeftControl),
        ControlFace.X => ControlAction.Key(KeyOf('r')),
        ControlFace.Y => ControlAction.Key(KeyOf('e')),
        ControlFace.LeftShoulder => ControlAction.Key(KeyOf('q')),
        ControlFace.RightShoulder => ControlAction.Key(KeyOf('f')),
        ControlFace.LeftTrigger => ControlAction.Mouse(MousePart.Right),
        ControlFace.RightTrigger => ControlAction.Mouse(MousePart.Left),
        ControlFace.LeftThumb => ControlAction.Key(UsKeyboard.LeftShift),
        ControlFace.RightThumb => ControlAction.Mouse(MousePart.Middle),
        ControlFace.View => ControlAction.Key(KeyOf('\t')),
        ControlFace.Menu => ControlAction.Key(Escape),
        _ => throw new UnreachableException(),
    };

    private static PresetControl[] EscapeAndTab() =>
    [
        Key(Escape, ControlAnchor.TopLeft, 30, 34),
        Key(KeyOf('\t'), ControlAnchor.TopLeft, 92, 34),
    ];

    private static PresetControl Pad(ControlFace face, ControlAnchor anchor, int x, int y, int size = 100) =>
        new(face, anchor, x, y, face.OwnAction()) { Size = size };

    private static PresetControl Key(int usage, ControlAnchor anchor, int x, int y) =>
        new(ControlFace.Key, anchor, x, y, ControlAction.Key(usage));

    private static PresetControl Mouse(MousePart part, ControlAnchor anchor, int x, int y) =>
        new(ControlFace.MouseButton, anchor, x, y, ControlAction.Mouse(part));

    private static PresetControl Wheel(int x, int y) =>
        new(ControlFace.Wheel, ControlAnchor.BottomRight, x, y, ControlAction.Mouse(MousePart.Wheel));

    private static PresetControl Keyboard(int x) =>
        new(ControlFace.Blank, ControlAnchor.BottomRight, x, 32, ControlAction.App(AppControl.Keyboard));

    private static int KeyOf(char character) =>
        UsKeyboard.TryFind(character, out var key) ? key.Usage : throw new UnreachableException();
}
