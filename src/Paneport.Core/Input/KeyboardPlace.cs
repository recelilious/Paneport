// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>Where the app's keyboard stands on a screen, in points.</summary>
/// <param name="Whole">All of it: the bar with its buttons and the keys below.</param>
/// <param name="Board">The keys.</param>
/// <param name="UnitWidth">How wide the place of a letter is.</param>
/// <param name="UnitHeight">How high it is.</param>
public readonly record struct KeyboardPlace(PadRect Whole, PadRect Board, double UnitWidth, double UnitHeight);
