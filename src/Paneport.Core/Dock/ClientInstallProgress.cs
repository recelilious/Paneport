// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>
/// How far unpacking is. Each package counts twice, once for the check against its pin and once for
/// the unpacking, both in the package's own bytes, so that the total is known from the start.
/// </summary>
/// <param name="Done">The bytes worked through.</param>
/// <param name="Total">The bytes in all.</param>
public sealed record ClientInstallProgress(long Done, long Total);
