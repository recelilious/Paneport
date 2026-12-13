// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

/// <summary>One version of a depot of an app.</summary>
/// <param name="AppId">The app that the depot's key and request codes are asked for.</param>
/// <param name="DepotId">The depot's ID.</param>
/// <param name="ManifestId">The manifest of the version.</param>
public sealed record DepotVersion(uint AppId, uint DepotId, ulong ManifestId);
