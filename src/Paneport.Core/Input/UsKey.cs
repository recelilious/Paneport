// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>A key of a US keyboard, and whether Shift is held with it.</summary>
/// <param name="Usage">The usage on the HID page 7.</param>
/// <param name="Shift">Whether the character needs Shift.</param>
public readonly record struct UsKey(int Usage, bool Shift);
