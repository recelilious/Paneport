// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>One report of one touch by one of the two views.</summary>
/// <param name="Id">The number that the reporter gave the touch, which no other touch of the run has.</param>
/// <param name="Owner">The view that reports.</param>
/// <param name="Phase">The phase.</param>
/// <param name="X">The position in points.</param>
/// <param name="Y">The position in points.</param>
/// <param name="TimestampSeconds">The time of the event.</param>
/// <param name="BelongsToGameView">
/// Whether the pass-through rule gave the touch's starting point to the game view. Only meaningful
/// for <see cref="TouchPhase.Began"/>.
/// </param>
public readonly record struct TouchSample(
    long Id,
    TouchOwner Owner,
    TouchPhase Phase,
    double X,
    double Y,
    double TimestampSeconds,
    bool BelongsToGameView = false);
