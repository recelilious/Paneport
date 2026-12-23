// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Launch;

/// <summary>What the scan of a Steam title's install folder cost (docs/design/steam-classification.md section 6).</summary>
/// <param name="Milliseconds">The time that it took.</param>
/// <param name="Files">How many files the walk met.</param>
/// <param name="BytesRead">How many bytes it read.</param>
public sealed record SteamScanCost(long Milliseconds, int Files, long BytesRead);
