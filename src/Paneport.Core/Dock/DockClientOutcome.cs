// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>What <see cref="IDockClientPreparer.PrepareAsync"/> found.</summary>
public enum DockClientOutcome
{
    /// <summary>The client's files in the prefix are the pinned ones, and a session may start.</summary>
    Ready,

    /// <summary>A package is not on storage any more, and the title page offers it again.</summary>
    PackageMissing,

    /// <summary>A package on storage does not match its pin, or is no zip file that can be read.</summary>
    PackagesUnusable,

    /// <summary>The packages are the pinned ones, and this app version cannot use what they hold.</summary>
    ContentNotSupported,

    /// <summary>The files could not be unpacked or checked for another reason.</summary>
    Failed,
}
