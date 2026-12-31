// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>A part or a condition of a launch option that has no member of its own.</summary>
/// <param name="Name">Its name as Steam gives it.</param>
/// <param name="Value">Its value, or null for a section.</param>
public sealed record SteamLaunchPart(string Name, string? Value);
