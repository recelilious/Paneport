// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>What the unpacking of a candidate build put into the prefix of the first try.</summary>
/// <param name="LibraryPackage">The package that held the library.</param>
/// <param name="LibrarySize">The size in bytes of the unpacked library.</param>
/// <param name="LibrarySha256">The SHA-256 of the unpacked library, as 64 lowercase hex digits.</param>
/// <param name="ListSha256">The SHA-256 of the list of the unpacked files, as 64 lowercase hex digits.</param>
/// <param name="Files">
/// Every file that the unpacking put into the client folder, its own marker included, relative to that
/// folder and with <c>/</c> between names.
/// </param>
public sealed record DockTryClient(
    string LibraryPackage, long LibrarySize, string LibrarySha256, string ListSha256, IReadOnlyCollection<string> Files);
