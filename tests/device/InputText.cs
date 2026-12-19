// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Input;

namespace Paneport.DeviceTest;

// What the Input page shows (docs/design/input.md section 11): for each gamepad slot the packet and
// the state as the host holds them, and the last key and mouse events as the host gave them back. Pure, which Paneport.Core.Tests compiles too; it names no host type, so the page converts
// what the host returned to the events of Paneport.Core.
internal static class InputText
{
    public const string Busy =
        "A game or a Windows session is active, so this page cannot take the input. Leave the game, then open the page again.";

    private static readonly (PadButtons Button, string Name)[] s_buttons =
    [
        (PadButtons.DPadUp, "DPadUp"),
        (PadButtons.DPadDown, "DPadDown"),
        (PadButtons.DPadLeft, "DPadLeft"),
        (PadButtons.DPadRight, "DPadRight"),
        (PadButtons.Menu, "Menu"),
        (PadButtons.View, "View"),
        (PadButtons.LeftThumb, "L3"),
        (PadButtons.RightThumb, "R3"),
        (PadButtons.LeftShoulder, "LB"),
        (PadButtons.RightShoulder, "RB"),
        (PadButtons.A, "A"),
        (PadButtons.B, "B"),
        (PadButtons.X, "X"),
        (PadButtons.Y, "Y"),
    ];

    public const string Starting = "Starting the capture.";

    public const string Slow =
        "The system's game controller service has not answered for 5 seconds. The page starts when it does; "
        + "the rest of the app keeps working.";

    public static string Unavailable(string type) =>
        string.Create(CultureInfo.InvariantCulture, $"This build cannot take the input here ({type}).");

    public static string Failed(string type) =>
        string.Create(CultureInfo.InvariantCulture, $"Reading the host's input failed ({type}). Leave the page and open it again.");

    // The pressed buttons by name, joined with plus signs.
    public static string ButtonNames(uint buttons)
    {
        var names = new List<string>();
        foreach (var (button, name) in s_buttons)
        {
            if ((buttons & (uint)button) != 0)
            {
                names.Add(name);
            }
        }

        var known = s_buttons.Aggregate(0u, (all, entry) => all | (uint)entry.Button);
        if ((buttons & ~known) != 0)
        {
            names.Add(string.Create(CultureInfo.InvariantCulture, $"0x{buttons & ~known:x}"));
        }

        return names.Count == 0 ? "none" : string.Join('+', names);
    }

    // One slot: its packet number, and its state, or that it is empty.
    public static string Slot(int slot, uint packet, InputEvent state)
    {
        if (state.State == 0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Slot {slot}: empty (packet {packet})");
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"Slot {slot}: packet {packet}, buttons {ButtonNames(state.Code)}, LT {state.LeftTrigger}, RT {state.RightTrigger}, "
            + $"L ({state.X}, {state.Y}), R ({state.RightX}, {state.RightY})");
    }

    // One event in a line.
    public static string Event(InputEvent inputEvent)
    {
        var down = inputEvent.State != 0 ? "down" : "up";
        return inputEvent.Kind switch
        {
            InputEventKind.Gamepad => inputEvent.State == 0
                ? string.Create(CultureInfo.InvariantCulture, $"pad {inputEvent.Id} gone")
                : string.Create(CultureInfo.InvariantCulture, $"pad {inputEvent.Id} {ButtonNames(inputEvent.Code)}"),
            InputEventKind.Key => KeyLine(inputEvent.Code, down),
            InputEventKind.MouseMove => string.Create(
                CultureInfo.InvariantCulture, $"mouse moved {Signed(inputEvent.X)}, {Signed(inputEvent.Y)}"),
            InputEventKind.MousePosition => string.Create(CultureInfo.InvariantCulture, $"mouse at {inputEvent.X}, {inputEvent.Y}"),
            InputEventKind.MouseButton => string.Create(CultureInfo.InvariantCulture, $"mouse {ButtonName(inputEvent.Code)} {down}"),
            InputEventKind.MouseWheel => string.Create(
                CultureInfo.InvariantCulture, $"wheel {Signed(inputEvent.X)}, {Signed(inputEvent.Y)}"),
            InputEventKind.Touch => string.Create(
                CultureInfo.InvariantCulture,
                $"touch {inputEvent.Id} {PhaseName(inputEvent.State)} at {inputEvent.X}, {inputEvent.Y}"),
            _ => string.Create(CultureInfo.InvariantCulture, $"event of kind {(uint)inputEvent.Kind}"),
        };
    }

    // What the capture has found: controllers with the extended gamepad profile, the keyboard and the mice.
    public static string Sources(int controllers, bool keyboard, int mice) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"Found: controllers {controllers}, keyboard {(keyboard ? "yes" : "no")}, mice {mice}.");

    // The whole page: the sources, the four slots, and the newest events with the count of dropped ones.
    public static string Page(string sources, IReadOnlyList<(uint Packet, InputEvent State)> slots, InputEventLog events)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(slots);
        ArgumentNullException.ThrowIfNull(events);

        var text = new StringBuilder();
        text.AppendLine(sources);
        text.AppendLine();
        text.AppendLine("Gamepad slots, as the host holds them");
        for (var slot = 0; slot < slots.Count; slot++)
        {
            text.AppendLine(Slot(slot, slots[slot].Packet, slots[slot].State));
        }

        text.AppendLine();
        text.AppendLine(string.Create(
            CultureInfo.InvariantCulture, $"Last events, newest first. Dropped by the host's full queue: {events.Dropped}."));
        var newest = events.Newest();
        if (newest.Count == 0)
        {
            text.AppendLine("none yet");
        }

        foreach (var inputEvent in newest)
        {
            text.AppendLine(Event(inputEvent));
        }

        return text.ToString().TrimEnd();
    }

    private static string Signed(int value) => value.ToString("+0;-0;0", CultureInfo.InvariantCulture);

    private static string KeyLine(uint usage, string down) => KeyName(usage) is { } name
        ? string.Create(CultureInfo.InvariantCulture, $"key {name} (usage {usage}) {down}")
        : string.Create(CultureInfo.InvariantCulture, $"key usage {usage} {down}");

    // The keys that a tester presses first; others show by their usage only.
    private static string? KeyName(uint usage) => usage switch
    {
        >= 4 and <= 29 => ((char)('A' + (int)usage - 4)).ToString(),
        >= 30 and <= 38 => ((char)('1' + (int)usage - 30)).ToString(),
        39 => "0",
        40 => "Enter",
        41 => "Escape",
        42 => "Backspace",
        43 => "Tab",
        44 => "Space",
        79 => "Right",
        80 => "Left",
        81 => "Down",
        82 => "Up",
        224 => "LeftControl",
        225 => "LeftShift",
        226 => "LeftAlt",
        227 => "LeftGui",
        228 => "RightControl",
        229 => "RightShift",
        230 => "RightAlt",
        231 => "RightGui",
        _ => null,
    };

    private static string ButtonName(uint button) => (MouseButton)button switch
    {
        MouseButton.Left => "left",
        MouseButton.Right => "right",
        MouseButton.Middle => "middle",
        MouseButton.Extra1 => "extra 1",
        MouseButton.Extra2 => "extra 2",
        _ => string.Create(CultureInfo.InvariantCulture, $"button {button}"),
    };

    private static string PhaseName(uint phase) => phase switch
    {
        1 => "began",
        2 => "moved",
        3 => "ended",
        4 => "cancelled",
        _ => string.Create(CultureInfo.InvariantCulture, $"phase {phase}"),
    };
}
