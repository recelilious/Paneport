// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>One pinned package file of a Valve client build (C-0007 section 6).</summary>
/// <param name="File">The served file name, with only letters, digits, dot, underscore and hyphen.</param>
/// <param name="Size">The size in bytes of the file exactly as the server sends it.</param>
/// <param name="Sha256">The SHA-256 of that file, as 64 lowercase hex digits.</param>
public sealed record ClientPackagePin(string File, long Size, string Sha256);
