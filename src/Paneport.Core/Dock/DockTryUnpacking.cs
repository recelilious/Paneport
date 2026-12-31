// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>What <see cref="IDockTryUnpacker.UnpackAsync"/> gave.</summary>
/// <param name="Client">The unpacked client, or null when it is not ready.</param>
/// <param name="Problem">Why it is not ready, a sentence without a path, or an empty text.</param>
public sealed record DockTryUnpacking(DockTryClient? Client, string Problem = "")
{
    /// <summary>
    /// Gets lines about the entries of the packages, with those that refused the build by name; they
    /// hold no local path.
    /// </summary>
    public IReadOnlyList<string> Details { get; init; } = [];
}
