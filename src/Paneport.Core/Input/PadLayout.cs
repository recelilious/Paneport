// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// The controls of an on-screen gamepad as data, with every number relative to the screen so that
/// one layout fits every screen (docs/design/input.md section 8).
/// </summary>
public sealed class PadLayout
{
    /// <summary>The name of the layout that the app ships.</summary>
    public const string StandardName = "standard";

    private PadLayout(string name, IReadOnlyList<PadElement> elements)
    {
        Name = name;
        Elements = elements;
    }

    /// <summary>Gets the layout that the app ships.</summary>
    public static PadLayout Standard { get; } = new(StandardName, BuildStandard());

    private static readonly PadLayout[] s_known = [Standard];

    /// <summary>Gets the layout's name, as the compatibility database names it.</summary>
    public string Name { get; }

    /// <summary>Gets the controls.</summary>
    public IReadOnlyList<PadElement> Elements { get; }

    /// <summary>Finds a layout by its name.</summary>
    /// <param name="name">The name, which may be null or one that this app does not know.</param>
    /// <returns>The named layout, or <see cref="Standard"/> so that an older app reads a newer entry.</returns>
    public static PadLayout Find(string? name) => FindKnown(name) ?? Standard;

    /// <summary>Tells whether this app ships a layout of a name, so that a caller can log a name it does not know.</summary>
    /// <param name="name">The name, which may be null.</param>
    /// <returns>True when <see cref="Find"/> gives the layout of that name and not the standard one as a fallback.</returns>
    public static bool Knows(string? name) => FindKnown(name) is not null;

    private static PadLayout? FindKnown(string? name)
    {
        foreach (var layout in s_known)
        {
            if (string.Equals(layout.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return layout;
            }
        }

        return null;
    }

    private static PadElement[] BuildStandard() =>
    [
        Stick("left-stick", PadSide.Left, "LS", "Left stick", 0.20, 0.66, 0.30, 0.42),
        new("dpad", PadElementKind.DPad, PadButtons.None, PadSide.Left, "D-pad", "Directional pad", PadAnchor.Left, 0.59, 0.80, 0.28, 0.28, 0.32, 0.32),
        Stick("right-stick", PadSide.Right, "RS", "Right stick", 0.61, 0.80, 0.30, 0.36),
        Face("a", PadButtons.A, "A", "A button", 0.235, 0.77),
        Face("b", PadButtons.B, "B", "B button", 0.09, 0.62),
        Face("x", PadButtons.X, "X", "X button", 0.38, 0.62),
        Face("y", PadButtons.Y, "Y", "Y button", 0.235, 0.47),
        Trigger("lt", PadSide.Left, "LT", "Left trigger", 0.12),
        Shoulder("lb", PadButtons.LeftShoulder, "LB", "Left bumper", PadAnchor.Left, 0.375),
        Shoulder("rb", PadButtons.RightShoulder, "RB", "Right bumper", PadAnchor.Right, 0.375),
        Trigger("rt", PadSide.Right, "RT", "Right trigger", 0.12),
        Small("view", PadButtons.View, "View", "Controller View button", PadAnchor.Middle, -0.12, 0.93, 0.10, 0.14),
        Small("menu", PadButtons.Menu, "Menu", "Controller Menu button", PadAnchor.Middle, 0.12, 0.93, 0.10, 0.14),
        Small("l3", PadButtons.LeftThumb, "L3", "Left stick button", PadAnchor.Left, 0.43, 0.48, 0.11, 0.14),
        Small("r3", PadButtons.RightThumb, "R3", "Right stick button", PadAnchor.Right, 0.55, 0.48, 0.11, 0.14),
    ];

    private static PadElement Stick(string id, PadSide side, string label, string name, double x, double y, double size, double hit) =>
        new(id, PadElementKind.Stick, PadButtons.None, side, label, name, AnchorOf(side), x, y, size, size, hit, hit);

    private static PadElement Face(string id, PadButtons button, string label, string name, double x, double y) =>
        new(id, PadElementKind.FaceButton, button, PadSide.Right, label, name, PadAnchor.Right, x, y, 0.14, 0.14, 0.16, 0.16);

    private static PadElement Trigger(string id, PadSide side, string label, string name, double x) =>
        new(id, PadElementKind.Trigger, PadButtons.None, side, label, name, AnchorOf(side), x, 0.22, 0.22, 0.12, 0.24, 0.16);

    private static PadElement Shoulder(string id, PadButtons button, string label, string name, PadAnchor anchor, double x) =>
        new(id, PadElementKind.Button, button, PadSide.Left, label, name, anchor, x, 0.22, 0.22, 0.12, 0.24, 0.16);

    private static PadElement Small(
        string id, PadButtons button, string label, string name, PadAnchor anchor, double x, double y, double size, double hit) =>
        new(id, PadElementKind.Button, button, PadSide.Left, label, name, anchor, x, y, size, size, hit, hit);

    private static PadAnchor AnchorOf(PadSide side) => side == PadSide.Left ? PadAnchor.Left : PadAnchor.Right;
}
