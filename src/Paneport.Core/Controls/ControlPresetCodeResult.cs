// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>What <see cref="ControlPresetCode.Read"/> found in a text.</summary>
/// <param name="Preset">The preset, or null.</param>
/// <param name="Problem">Why there is none.</param>
public readonly record struct ControlPresetCodeResult(ControlPreset? Preset, ControlPresetCodeProblem Problem);
