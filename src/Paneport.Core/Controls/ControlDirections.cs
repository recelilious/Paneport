// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.Core.Controls;

// The keys or buttons of an action that has one for each direction.
internal static class ControlDirections
{
    // No way at all.
    public const int NoWay = -1;

    // How far a push may leave the 45 degrees of its way before it takes the next one, as a part of them: 5 degrees.
    // A finger that rests between two ways does not press and let go again and again.
    private const double Beyond = 5 / 45.0;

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

    // Which of the eight ways a push goes, whose y counts up: 0 for up, then on to the right. Each has 45 degrees, and
    // the one that the same finger went before has a little more.
    public static int WayOf(double x, double y, int before)
    {
        var turn = Math.Atan2(x, y) / (Math.PI / 4);
        return before != NoWay && Math.Abs(Math.IEEERemainder(turn - before, 8)) <= 0.5 + Beyond
            ? before
            : ((int)Math.Round(turn, MidpointRounding.AwayFromZero) + 8) % 8;
    }

    // The one or two of the directions that a way has.
    public static ControlAction[] At(ControlAction[] directions, int way)
    {
        if (way == NoWay)
        {
            return [];
        }

        var first = directions[way / 2];
        return way % 2 == 0 ? [first] : [first, directions[((way / 2) + 1) % 4]];
    }

    // The same as bits: 1 for up, 2 for right, 4 for down and 8 for left.
    public static int ArmsOf(int way) => way == NoWay ? 0
        : (1 << (way / 2)) | (way % 2 == 0 ? 0 : 1 << (((way / 2) + 1) % 4));

    private static ControlAction[] Keys(string characters) =>
        [.. characters.Select(character => ControlAction.Key(UsKeyboard.TryFind(character, out var key) ? key.Usage : 0))];
}
