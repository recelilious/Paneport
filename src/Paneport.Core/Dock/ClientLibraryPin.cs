// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>
/// The pin of the library that the Dock host loads, which lies inside one of a build's packages
/// (<c>docs/design/dock-host.md</c> section 2.5). The Dock host's interface depends on exactly this
/// file, so it is pinned apart from the packages.
/// </summary>
/// <param name="File">The library's name directly in the client folder, always <see cref="RequiredFile"/>.</param>
/// <param name="Size">The size in bytes of the unpacked library.</param>
/// <param name="Sha256">The SHA-256 of the unpacked library, as 64 lowercase hex digits.</param>
public sealed record ClientLibraryPin(string File, long Size, string Sha256)
{
    /// <summary>The only library that a build may pin.</summary>
    public const string RequiredFile = "steamclient64.dll";
}
