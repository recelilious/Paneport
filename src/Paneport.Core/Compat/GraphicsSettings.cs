// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Heat;

namespace Paneport.Core.Compat;

/// <summary>
/// The <c>graphics</c> object of a title entry (C-0008 section 2). A null member is not set.
/// </summary>
/// <remarks>
/// Each member is a setting of its own, so a layer replaces single members: a user's render
/// scale leaves the reviewed frame-rate cap in place.
/// </remarks>
public sealed record GraphicsSettings
{
    /// <summary>
    /// Gets the internal resolution as a fraction of the output, greater than 0 and at most 1.
    /// </summary>
    public double? RenderScale { get; init; }

    /// <summary>Gets how MetalFX upscales the internal resolution.</summary>
    public MetalFxMode? MetalFx { get; init; }

    /// <summary>
    /// Gets the frame-rate cap. It must divide the display's refresh rate, which only the running
    /// session knows, so the session checks that.
    /// </summary>
    public int? FrameRateCap { get; init; }

    /// <summary>
    /// Gets the heat preset, which says which frame rate cap applies in each thermal state; without it the
    /// one in the user's defaults applies. It is the user's choice, which only the user's defaults and the
    /// device layer hold.
    /// </summary>
    public HeatPreset? HeatPreset { get; init; }

    /// <summary>
    /// Gets the shape of the monitor that the game sees. With another shape than the screen's, the picture
    /// stands in the middle of it with black beside it. C-0008 section 5 lets this optional member change
    /// the schema alone (docs/design/compat-db.md).
    /// </summary>
    public AspectRatio? AspectRatio { get; init; }
}
