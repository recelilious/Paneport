// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.Core.Controls;

/// <summary>A control preset of the user's own.</summary>
/// <param name="Id">Its id, by which settings name it (<see cref="ControlPresetNames.NewOwn"/>).</param>
/// <param name="Title">The title that it belongs to, or null for one that all titles share.</param>
/// <param name="Preset">The preset.</param>
public sealed record OwnPreset(string Id, TitleId? Title, ControlPreset Preset);
