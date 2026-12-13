// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>A mapping of the process that a scan reports.</summary>
/// <param name="Address">Where it starts.</param>
/// <param name="Size">Its size in bytes.</param>
/// <param name="Protection">Its current protection, such as <c>rwx</c>.</param>
/// <param name="MaximumProtection">The most that the system would allow it, such as <c>rwx</c>.</param>
public readonly record struct RegionRange(ulong Address, ulong Size, string Protection, string MaximumProtection);
