// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>Where the title's picture stands.</summary>
public sealed record PresetPicture
{
    /// <summary>
    /// Gets whether the picture is smaller and the controls stand beside it. Otherwise it fills the screen and the
    /// controls lie over it.
    /// </summary>
    public bool IsBesideControls { get; init; }

    /// <summary>
    /// Gets the size of the smaller picture in percent of its usual one, for a picture without a <see cref="Frame"/>.
    /// </summary>
    public int Size { get; init; } = 100;

    /// <summary>Gets the color around the smaller picture.</summary>
    public PictureBorder Border { get; init; } = PictureBorder.Graphite;

    /// <summary>
    /// Gets what the user made of the smaller picture, or null for the title's own shape at the usual place.
    /// </summary>
    public PictureFrame? Frame { get; init; }
}
