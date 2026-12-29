// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>A row of keys and buttons that one touch sends.</summary>
/// <param name="Name">The name that the user gave it.</param>
/// <param name="Play">How often it runs.</param>
/// <param name="Steps">What it does, in this order.</param>
public sealed record ControlMacro(string Name, MacroPlay Play, IReadOnlyList<MacroStep> Steps);
