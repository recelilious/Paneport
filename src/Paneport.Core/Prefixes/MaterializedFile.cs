// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Prefixes;

/// <summary>A file that the installer copies from the bundle's wine folder into a prefix.</summary>
/// <param name="Path">Where the file goes, relative to the prefix, with forward slashes.</param>
/// <param name="From">The source, relative to the bundle's wine folder, such as <c>aarch64-windows/kernel32.dll</c>.</param>
public sealed record MaterializedFile(string Path, string From);
