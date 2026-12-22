// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>What the packages of a client build give when they are unpacked, as a build pins it.</summary>
/// <param name="Library">The size and SHA-256 of the library that the Dock host loads.</param>
/// <param name="ListSha256">The SHA-256 of the list of every unpacked file, as 64 lowercase hex digits.</param>
public sealed record ClientUnpackedPins(ClientLibraryPin Library, string ListSha256);
