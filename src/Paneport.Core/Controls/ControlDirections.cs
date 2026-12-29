// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.Core.Controls;

// The keys or buttons of an action that has one for each direction.
internal static class ControlDirections
{
    private static readonly ControlAction[] s_dpad =
    [
        ControlAction.Pad(PadPart.DPadUp), ControlAction.Pad(PadPart.DPadRight),
        ControlAction.Pad(PadPart.DPadDown), ControlAction.Pad(PadPart.DPadLeft),
    ];

    private static readonly ControlAction[] s_wasd = Keys("wdsa");
    private static readonly ControlAction[] s_digits = Keys("1234");
    private static readonly ControlAction[] s_arrows =
        [ControlAction.Key(0x52), ControlAction.Key(0x4f), ControlAction.Key(0x51), ControlAction.Key(0x50)];

    // Those for up, right, down and left, or null for any other action.
    public static ControlAction[]? Of(ControlAction action) => action.Kind switch
    {
        ControlActionKind.Pad when (PadPart)action.Value == PadPart.DPad => s_dpad,
        ControlActionKind.DirectionKeys => (DirectionKeys)action.Value switch
        {
            DirectionKeys.Arrows => s_arrows,
            DirectionKeys.Digits => s_digits,
            _ => s_wasd,
        },
        _ => null,
    };

    // The one or two of them for a push, whose y counts up. Each of the eight ways has 45 degrees.
    public static ControlAction[] At(ControlAction[] directions, double x, double y)
    {
        var way = (int)Math.Round(Math.Atan2(x, y) / (Math.PI / 4), MidpointRounding.AwayFromZero);
        var eighth = ((way % 8) + 8) % 8;
        var first = directions[eighth / 2];
        return eighth % 2 == 0 ? [first] : [first, directions[((eighth / 2) + 1) % 4]];
    }

    private static ControlAction[] Keys(string characters) =>
        [.. characters.Select(character => ControlAction.Key(UsKeyboard.TryFind(character, out var key) ? key.Usage : 0))];
}
