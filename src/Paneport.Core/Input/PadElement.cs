// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// One control of a <see cref="PadLayout"/>. Every number is in the frame's unit height. A center's
/// x counts from the control's anchor, so that the controls of one thumb keep their distances on a
/// screen of any shape (docs/design/input.md section 8).
/// </summary>
/// <param name="Id">A name that is unique within the layout.</param>
/// <param name="Kind">The kind.</param>
/// <param name="Buttons">The buttons that a button presses, which is none for the other kinds.</param>
/// <param name="Side">The side of a trigger or a stick.</param>
/// <param name="Label">The short text that the control shows.</param>
/// <param name="Name">What a screen reader calls the control, in words.</param>
/// <param name="Anchor">What the center's x counts from.</param>
/// <param name="CenterX">The center: the distance from the anchored edge, or right of the middle.</param>
/// <param name="CenterY">The center, as a fraction of the unit height.</param>
/// <param name="Width">The drawn width, as a fraction of the unit height.</param>
/// <param name="Height">The drawn height, as a fraction of the unit height.</param>
/// <param name="HitWidth">The width that takes touches, as a fraction of the unit height.</param>
/// <param name="HitHeight">The height that takes touches, as a fraction of the unit height.</param>
public sealed record PadElement(
    string Id,
    PadElementKind Kind,
    PadButtons Buttons,
    PadSide Side,
    string Label,
    string Name,
    PadAnchor Anchor,
    double CenterX,
    double CenterY,
    double Width,
    double Height,
    double HitWidth,
    double HitHeight);
