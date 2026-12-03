// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Serialization;

namespace Paneport.Core.Jit;

/// <summary>
/// One entry of <c>compat/ios-builds.json</c>: an iOS build on which the JIT request protocol was
/// verified, on one device model (C-0006 section 6).
/// </summary>
/// <param name="IosVersion">The iOS version, such as <c>26.1</c>.</param>
/// <param name="IosBuild">The iOS build, such as <c>23B85</c>.</param>
/// <param name="DeviceModel">The device's model identifier, such as <c>iPhone18,1</c>.</param>
/// <param name="Evidence">The paths of the evidence records, oldest first.</param>
public sealed record VerifiedIosBuild(
    [property: JsonRequired] string IosVersion,
    [property: JsonRequired] string IosBuild,
    [property: JsonRequired] string DeviceModel,
    [property: JsonRequired] IReadOnlyList<string> Evidence);
