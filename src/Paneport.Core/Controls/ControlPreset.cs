// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>
/// What stands on the screen while a title runs, what each control sends, and what touches on the picture do
/// (C-0008 section 7).
/// </summary>
/// <remarks>
/// It holds words that the user chose, so nothing writes it to a log. Two presets are the same when
/// <see cref="ControlPresetCode"/> gives the same text for them: the lists make a record's own comparison useless.
/// </remarks>
/// <param name="Name">The name.</param>
/// <param name="Kind">The kind, by the faces of the controls.</param>
public sealed record ControlPreset(string Name, ControlPresetKind Kind)
{
    /// <summary>Gets where the title's picture stands.</summary>
    public PresetPicture Picture { get; init; } = new();

    /// <summary>Gets the size of all controls in percent.</summary>
    public int Size { get; init; } = 100;

    /// <summary>Gets how strongly the controls are drawn in percent. At 0 they are not seen and still work.</summary>
    public int Strength { get; init; } = 100;

    /// <summary>Gets what touches on the picture do.</summary>
    public PresetMouse Mouse { get; init; } = new();

    /// <summary>Gets the button of the menu, which every preset has.</summary>
    public PresetMenuButton MenuButton { get; init; } = new();

    /// <summary>Gets how the left stick answers, and a <see cref="ControlFace.Stick"/>.</summary>
    public StickFeel LeftStick { get; init; } = new();

    /// <summary>Gets how the right stick answers.</summary>
    public StickFeel RightStick { get; init; } = new();

    /// <summary>Gets the controls. A later one lies above an earlier one.</summary>
    public IReadOnlyList<PresetControl> Controls { get; init; } = [];

    /// <summary>Gets the macros, which controls name by their place.</summary>
    public IReadOnlyList<ControlMacro> Macros { get; init; } = [];

    /// <summary>
    /// Gets whether the title gets the gamepad and nothing else from the controls. Only then can the user turn the
    /// mouse by touch off and on (<c>touchMouse</c> of C-0008 section 2).
    /// </summary>
    public bool SendsGamepadAlone => SendsGamepad
        && Sent.All(action => action.Kind is ControlActionKind.Pad or ControlActionKind.None or ControlActionKind.App);

    /// <summary>
    /// Gets whether any control sends the gamepad. Where none does, the title gets no gamepad at all
    /// (<see cref="Input.GameInputRouter.OnScreenSendsGamepad"/>).
    /// </summary>
    public bool SendsGamepad => Sent.Any(action => action.Kind == ControlActionKind.Pad);

    // What a finger on the picture does as the mouse. While the app's keyboard is open, while the user has turned the
    // on-screen controls off, or before the game's first picture, it is always the mouse (C-0008 section 7), and else
    // unless the switch "Disable the touch mouse" counts and is on. A preset's mouse that is off has no way to click
    // of its own, so where a finger has to be the mouse all the same, it points, and taps and holds click. They do
    // that also for a mouse that only buttons click: these are away then, or send a gamepad.
    internal PresetMouse TouchMouseFor(bool hasSwitch, bool isDisabled, bool isAlwaysMouse) =>
        hasSwitch && isDisabled && !isAlwaysMouse
            ? Mouse.With(MouseMovement.Off) with { Clicks = MouseClicks.ControlsOnly }
        : (hasSwitch || isAlwaysMouse) && Mouse.Movement == MouseMovement.Off
            ? Mouse with { Movement = MouseMovement.Direct, Clicks = MouseClicks.TapAndHold }
        : isAlwaysMouse && Mouse.Clicks == MouseClicks.ControlsOnly
            ? Mouse with { Clicks = MouseClicks.TapAndHold }
        : Mouse;

    // Everything that the controls can send, with the steps of the macros that they start.
    private IEnumerable<ControlAction> Sent => Controls.SelectMany(control => SentBy(control.Action).Append(control.EdgeAction));

    private IEnumerable<ControlAction> SentBy(ControlAction action) =>
        action.Kind != ControlActionKind.Macro ? [action]
        : (uint)action.Value < (uint)Macros.Count ? Macros[action.Value].Steps.Select(step => step.Action)
        : [];
}
