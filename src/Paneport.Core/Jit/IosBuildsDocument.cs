// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Serialization;

namespace Paneport.Core.Jit;

// The shape of compat/ios-builds.json (compat/schema/ios-builds.schema.json).
internal sealed record IosBuildsDocument(
    [property: JsonRequired] int SchemaVersion,
    [property: JsonRequired] IReadOnlyList<VerifiedIosBuild> Builds);
