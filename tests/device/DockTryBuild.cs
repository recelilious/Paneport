// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Dock;

namespace Paneport.DeviceTest;

// The candidate build of the first try and the arguments of the test build of dockhost.exe for both rounds
// (docs/design/dock-host.md section 10). Both live only in this flavor: client-pins.json names no
// candidate, and the shipped app holds no argument of either round.
internal static class DockTryBuild
{
    // The version of the candidate and its plain zips, each with its served name, its size in bytes and its
    // SHA-256 in lowercase. Both are empty while no candidate is set.
    private const string Version = "";
    private static readonly IReadOnlyList<ClientPackagePin> s_packages = [];

    // Null while no candidate is set. Half a candidate throws, which the developer menu shows as a failure.
    public static DockTryCandidate? Candidate(Uri updateServer) => Candidate(updateServer, Version, s_packages);

    // The second round hands the version to the program, which takes a number above 0 alone. A version of
    // another form is refused here, before the first round, and not after it.
    internal static DockTryCandidate? Candidate(Uri updateServer, string version, IReadOnlyList<ClientPackagePin> packages)
    {
        if (version.Length == 0 && packages.Count == 0)
        {
            return null;
        }

        return ulong.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number > 0 && version == number.ToString(CultureInfo.InvariantCulture)
                ? DockTryCandidate.Create(updateServer, version, packages)
                : throw new ArgumentException("The candidate's version is no plain decimal number above 0 within 64 bits.", nameof(version));
    }

    public static IReadOnlyList<string> Arguments(DockTryClient client) => ["--try", .. LibraryArguments(client)];

    // The second round also takes the version, against which it judges what the client says of itself.
    public static IReadOnlyList<string> SecondRoundArguments(ClientBuildPin build, DockTryClient client) =>
        ["--second-round", .. LibraryArguments(client), "--build", build.Id];

    private static IReadOnlyList<string> LibraryArguments(DockTryClient client) =>
    [
        "--client",
        DockLaunchRequest.ClientFolder,
        "--library",
        string.Create(CultureInfo.InvariantCulture, $"{client.LibrarySize}:{client.LibrarySha256}"),
    ];
}
