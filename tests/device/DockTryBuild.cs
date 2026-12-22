// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Dock;

namespace Paneport.DeviceTest;

// The candidate build of the first try and the arguments of the test build of dockhost.exe
// (docs/design/dock-host.md section 10). Both live only in this flavor: client-pins.json names no
// candidate, and the shipped app holds no argument of the try.
internal static class DockTryBuild
{
    // The version of the candidate and its plain zips, each with its served name, its size in bytes and its
    // SHA-256 in lowercase. Both are empty while no candidate is set.
    private const string Version = "";
    private static readonly IReadOnlyList<ClientPackagePin> s_packages = [];

    // Null while no candidate is set. Half a candidate throws, which the developer menu shows as a failure.
    public static DockTryCandidate? Candidate(Uri updateServer) =>
        Version.Length == 0 && s_packages.Count == 0 ? null : DockTryCandidate.Create(updateServer, Version, s_packages);

    public static IReadOnlyList<string> Arguments(DockTryClient client) =>
    [
        "--try",
        "--client",
        DockLaunchRequest.ClientFolder,
        "--library",
        string.Create(CultureInfo.InvariantCulture, $"{client.LibrarySize}:{client.LibrarySha256}"),
    ];
}
