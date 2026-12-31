// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

// The forms that the bits of a preset have, and the texts behind them. The number stands in front of a text. Every form
// stays readable for good, and a preset is written in the first one that has room for all of it.
internal enum ControlPresetForm
{
    // Of the first controls of a game.
    First = 1,

    // With the user's own frame of the picture, the button of the menu, and room for presets for an upright phone.
    Second = 2,
}
