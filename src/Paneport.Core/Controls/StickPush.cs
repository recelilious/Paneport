// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

// What a push of a stick or a d-pad gives, for a finger on the screen and for a real controller alike
// (docs/design/control-presets.md section 9). A push counts from -1 to 1, right and up positive.
internal static class StickPush
{
    // From which part of its way on a stick or a d-pad presses a direction, and how much further back it lets go of it.
    private const double DirectionFrom = 0.25;
    private const double DirectionKeeps = 0.05;

    // Where a stick counts as pushed to its edge, and until where it still does, so that one that rests there
    // does not press and let go again and again.
    private const double EdgeFrom = 0.97;
    private const double EdgeUntil = 0.9;

    // What a stick that is pushed all the way moves the mouse in a second, at the usual speed.
    private const double CountsOfASecond = 900;
    private const double UsualSpeed = 50;

    // A push that does not go further than all the way, and how far it goes.
    public static (double X, double Y, double Length) Within(double x, double y)
    {
        var length = Math.Sqrt((x * x) + (y * y));
        return length > 1 ? (x / length, y / length, 1) : (x, y, length);
    }

    // Which of the eight ways a push goes (ControlDirections), after the one that the same push went before. The curve
    // of a stick has no say in this, because a key is down or up.
    public static int WayOf((double X, double Y, double Length) push, StickFeel? feel, int before)
    {
        var from = Math.Max(DirectionFrom, (feel?.DeadZone.Inner ?? 0) / 100.0);
        return push.Length >= (before == ControlDirections.NoWay ? from : from - DirectionKeeps)
            ? ControlDirections.WayOf(push.X, push.Y, before)
            : ControlDirections.NoWay;
    }

    // What the title gets for how far: by the feel of a stick, and all or nothing without one, as for a d-pad.
    public static double Answer(StickFeel? feel, double length, int way) =>
        feel?.AnswerTo(length) ?? (way == ControlDirections.NoWay ? 0 : 1);

    // Where a stick or the mouse goes.
    public static (double X, double Y) Sent(double x, double y, double length, double answer)
    {
        var share = length > 0 ? answer / length : 0;
        return (x * share, y * share);
    }

    // The keys or buttons that the push holds, each of them once.
    public static ControlAction[] Held(
        ControlAction[] directions, ControlAction edge, double length, int way, ref bool isAtEdge)
    {
        isAtEdge = length >= (isAtEdge ? EdgeUntil : EdgeFrom);
        var wanted = ControlDirections.At(directions, way);
        return isAtEdge && edge != ControlAction.None ? [.. wanted.Append(edge).Distinct()] : wanted;
    }

    // The motion of the mouse in counts a second, right and down positive.
    public static (double X, double Y) MouseSpeed(double x, double y, PresetMouse mouse)
    {
        var speed = CountsOfASecond * mouse.Speed / UsualSpeed;
        return (x * speed, -y * speed);
    }
}
