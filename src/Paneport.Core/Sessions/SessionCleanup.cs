// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;

namespace Paneport.Core.Sessions;

/// <summary>The cleanup of Valve's cached login state after a session.</summary>
/// <param name="State">Whether it ran.</param>
/// <param name="Counts">What it did; meaningful only for <see cref="SessionCleanupState.Ran"/>.</param>
public readonly record struct SessionCleanup(SessionCleanupState State, ValveCacheCleanResult Counts);
