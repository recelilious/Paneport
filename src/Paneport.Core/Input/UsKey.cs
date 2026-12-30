// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>A key of a US keyboard, and what is held with it.</summary>
/// <param name="Usage">The usage on the HID page 7.</param>
/// <param name="Modifiers">The keys held with it.</param>
public readonly record struct UsKey(int Usage, KeyModifiers Modifiers = KeyModifiers.None);
