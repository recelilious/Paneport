// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>
/// The shape, the size and the place that the user gave the title's picture beside the controls. The numbers are parts
/// of the screen, so that the whole picture is in sight on every phone, however it is held.
/// </summary>
/// <param name="Shape">The shape.</param>
/// <param name="Size">The size in percent of the largest picture of that shape that the screen has room for.</param>
/// <param name="X">
/// How much of the room beside the picture lies to its left, in thousandths: 0 is the left edge of the screen, 500 its
/// middle and 1000 the right edge.
/// </param>
/// <param name="Y">The same for the room above it: 0 is the upper edge and 1000 the lower one.</param>
public sealed record PictureFrame(PictureShape Shape, int Size, int X, int Y);
