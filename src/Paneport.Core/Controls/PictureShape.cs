// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>The shape that a preset gives the title's picture beside the controls.</summary>
public enum PictureShape
{
    /// <summary>The title's own, which is 16:9 for a title that is to fill the screen.</summary>
    OfTheTitle,

    /// <summary>The screen's, as the phone is held.</summary>
    Screen,

    /// <summary>16:9.</summary>
    Ratio16x9,

    /// <summary>4:3.</summary>
    Ratio4x3,

    /// <summary>1:1.</summary>
    Square,

    /// <summary>3:4, higher than wide.</summary>
    Ratio3x4,

    /// <summary>9:16, higher than wide.</summary>
    Ratio9x16,

    /// <summary>The screen's, turned by 90 degrees.</summary>
    ScreenTurned,
}
