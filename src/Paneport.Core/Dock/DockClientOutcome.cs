// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>What <see cref="IDockClientPreparer.PrepareAsync"/> found.</summary>
public enum DockClientOutcome
{
    /// <summary>The client's files in the prefix are the pinned ones, and a session may start.</summary>
    Ready,

    /// <summary>A package on storage is missing or does not match its pin, or does not hold what the pins say.</summary>
    PackagesUnusable,

    /// <summary>The files could not be unpacked or checked for another reason.</summary>
    Failed,
}
