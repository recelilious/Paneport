// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.Core.Controls;

/// <summary>What a control shows besides its face.</summary>
/// <param name="IsHeld">Whether a finger is on it, or the macro that it started runs.</param>
/// <param name="IsLocked">Whether it holds down what it sends until the next touch.</param>
/// <param name="Middle">Where a stick that follows the finger stands meanwhile, or null for its usual place.</param>
/// <param name="PushX">How far a stick or d-pad is pushed, from -1 to 1, right positive.</param>
/// <param name="PushY">The same upwards.</param>
/// <param name="Turn">How far a finger has turned the wheel, in points, up positive.</param>
/// <param name="Arms">
/// The arms of a d-pad whose direction it sends now: 1 for up, 2 for right, 4 for down and 8 for left, or the sum of two.
/// </param>
public readonly record struct ControlShown(
    bool IsHeld, bool IsLocked = false, PadPoint? Middle = null, double PushX = 0, double PushY = 0, double Turn = 0,
    int Arms = 0);
