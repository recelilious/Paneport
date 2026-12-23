// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Input;

namespace Paneport.DeviceTest;

// What the Input page shows (docs/design/input.md section 11): for each gamepad slot the packet and
// the state as the host holds them, what is held now, and the last key and mouse events as the host gave
// them back. Pure, which Paneport.Core.Tests compiles too; it names no host type, so the page converts
// what the host returned to the events of Paneport.Core. The names and the sum of the events are
// Paneport.Core's (InputNames, InputState), which the player's Input check page uses too.
internal static class InputText
{
    public const string Busy =
        "A game or a Windows session is active, so this page cannot take the input. Leave the game, then open the page again.";

    public const string Starting = "Starting the capture.";

    public const string Slow =
        "The system's game controller service has not answered for 5 seconds. The page starts when it does; "
        + "the rest of the app keeps working.";

    public static string Unavailable(string type) =>
        string.Create(CultureInfo.InvariantCulture, $"This build cannot take the input here ({type}).");

    public static string Failed(string type) =>
        string.Create(CultureInfo.InvariantCulture, $"Reading the host's input failed ({type}). Leave the page and open it again.");

    // One slot: its packet number, and its state, or that it is empty.
    public static string Slot(int slot, uint packet, PadState? pad)
    {
        if (pad is not { } state)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Slot {slot}: empty (packet {packet})");
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"Slot {slot}: packet {packet}, buttons {InputNames.OfPadButtons((uint)state.Buttons)}, LT {state.LeftTrigger}, RT {state.RightTrigger}, "
            + $"L ({state.LeftX}, {state.LeftY}), R ({state.RightX}, {state.RightY})");
    }

    // One event in a line.
    public static string Event(InputEvent inputEvent)
    {
        var down = inputEvent.State != 0 ? "down" : "up";
        return inputEvent.Kind switch
        {
            InputEventKind.Gamepad => inputEvent.State == 0
                ? string.Create(CultureInfo.InvariantCulture, $"pad {inputEvent.Id} gone")
                : string.Create(CultureInfo.InvariantCulture, $"pad {inputEvent.Id} {InputNames.OfPadButtons(inputEvent.Code)}"),
            InputEventKind.Key => KeyLine(inputEvent.Code, down),
            InputEventKind.MouseMove => string.Create(
                CultureInfo.InvariantCulture, $"mouse moved {Signed(inputEvent.X)}, {Signed(inputEvent.Y)}"),
            InputEventKind.MousePosition => string.Create(CultureInfo.InvariantCulture, $"mouse at {inputEvent.X}, {inputEvent.Y}"),
            InputEventKind.MouseButton => string.Create(CultureInfo.InvariantCulture, $"mouse {InputNames.OfMouseButton(inputEvent.Code)} {down}"),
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

    // The whole page: the sources, the four slots, what is held now, and the newest events with the count of dropped ones.
    public static string Page(string sources, IReadOnlyList<uint> packets, InputState state, InputEventLog events)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(packets);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(events);

        var text = new StringBuilder();
        text.AppendLine(sources);
        text.AppendLine();
        text.AppendLine("Gamepad slots, as the host holds them");
        for (var slot = 0; slot < packets.Count; slot++)
        {
            text.AppendLine(Slot(slot, packets[slot], state.Pad(slot)));
        }

        text.AppendLine();
        text.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Held now: keys {InputNames.OfKeys(state.Keys)}, mouse buttons {InputNames.OfMouseButtons(state.MouseButtons)}."));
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

    private static string KeyLine(uint usage, string down) => InputNames.OfKey(usage) is { } name
        ? string.Create(CultureInfo.InvariantCulture, $"key {name} (usage {usage}) {down}")
        : string.Create(CultureInfo.InvariantCulture, $"key usage {usage} {down}");

    private static string PhaseName(uint phase) => phase switch
    {
        1 => "began",
        2 => "moved",
        3 => "ended",
        4 => "cancelled",
        _ => string.Create(CultureInfo.InvariantCulture, $"phase {phase}"),
    };
}
