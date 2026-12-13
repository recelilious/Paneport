// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// The controls of an on-screen gamepad as data, with every number a fraction so that one layout
/// fits every screen (docs/design/input.md section 8).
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
    public static PadLayout Find(string? name)
    {
        foreach (var layout in s_known)
        {
            if (string.Equals(layout.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return layout;
            }
        }

        return Standard;
    }

    private static PadElement[] BuildStandard() =>
    [
        Stick("left-stick", PadSide.Left, "LS", 0.10, 0.66, 0.30, 0.42),
        new("dpad", PadElementKind.DPad, PadButtons.None, PadSide.Left, "D-pad", 0.30, 0.80, 0.28, 0.28, 0.32, 0.32),
        Stick("right-stick", PadSide.Right, "RS", 0.69, 0.80, 0.30, 0.36),
        Face("a", PadButtons.A, "A", 0.88, 0.77),
        Face("b", PadButtons.B, "B", 0.955, 0.62),
        Face("x", PadButtons.X, "X", 0.805, 0.62),
        Face("y", PadButtons.Y, "Y", 0.88, 0.47),
        Trigger("lt", PadSide.Left, "LT", 0.06),
        Shoulder("lb", PadButtons.LeftShoulder, "LB", 0.19),
        Shoulder("rb", PadButtons.RightShoulder, "RB", 0.81),
        Trigger("rt", PadSide.Right, "RT", 0.94),
        Small("view", PadButtons.View, "View", 0.44, 0.93, 0.10, 0.14),
        Small("menu", PadButtons.Menu, "Menu", 0.56, 0.93, 0.10, 0.14),
        Small("l3", PadButtons.LeftThumb, "L3", 0.22, 0.48, 0.11, 0.14),
        Small("r3", PadButtons.RightThumb, "R3", 0.72, 0.48, 0.11, 0.14),
    ];

    private static PadElement Stick(string id, PadSide side, string label, double x, double y, double size, double hit) =>
        new(id, PadElementKind.Stick, PadButtons.None, side, label, x, y, size, size, hit, hit);

    private static PadElement Face(string id, PadButtons button, string label, double x, double y) =>
        new(id, PadElementKind.FaceButton, button, PadSide.Right, label, x, y, 0.14, 0.14, 0.16, 0.16);

    private static PadElement Trigger(string id, PadSide side, string label, double x) =>
        new(id, PadElementKind.Trigger, PadButtons.None, side, label, x, 0.22, 0.22, 0.12, 0.24, 0.16);

    private static PadElement Shoulder(string id, PadButtons button, string label, double x) =>
        new(id, PadElementKind.Button, button, PadSide.Left, label, x, 0.22, 0.22, 0.12, 0.24, 0.16);

    private static PadElement Small(string id, PadButtons button, string label, double x, double y, double size, double hit) =>
        new(id, PadElementKind.Button, button, PadSide.Left, label, x, y, size, size, hit, hit);
}
