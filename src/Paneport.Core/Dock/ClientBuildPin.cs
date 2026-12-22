// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>One supported build of Valve's client and the package files that make it up.</summary>
/// <param name="Id">The build's identifier, with only letters, digits, dot, underscore and hyphen.</param>
/// <param name="Packages">The pinned package files, with no name twice.</param>
/// <param name="Library">The pin of the library that the Dock host loads, which one of the packages holds.</param>
public sealed record ClientBuildPin(string Id, IReadOnlyList<ClientPackagePin> Packages, ClientLibraryPin Library);
