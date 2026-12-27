// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Dock;

namespace Paneport.DeviceTest;

// The candidate build of the first try, the step of the third round that a package is built for,
// and the arguments of the test build of dockhost.exe for the three rounds
// (docs/design/dock-host.md section 10). All of it lives only in this flavor: client-pins.json
// names no candidate, and the shipped app holds no argument of a round.
internal static class DockTryBuild
{
    // The version of the candidate and its plain zips, each with its served name, its size in bytes and its
    // SHA-256 in lowercase. Both are empty while no candidate is set.
    private const string Version = "1797911173";
    private static readonly IReadOnlyList<ClientPackagePin> s_packages =
    [
        new("bins_win64.zip.ce2fc7b3b3d461621668b4de36bf9ba59ffdd956", 72768158, "ae4f05b1baf411d7f560621f664fcdf23946a7b5e984e316bf93b449bbde6f7c"),
        new("bins_misc_win64.zip.b27e50d4a585daccd289fd5703bbff407daa08fd", 15951521, "77b2889dd14f7ba90c0b163f3a1b901dbd8dd061f5e594aab2b735baa6672aff"),
        new("bins_codecs_win64.zip.8216c755efbb8503887f2fff15f958cf4b05157d", 13244990, "532799cfdfba17fc60a19b86e5d1ded28b9bef01bf9c50bb21f9fac73caa8204"),
        new("bins_hardware_win64.zip.827a01a60b8b7fd6c3df0f00c938f6c97b03276b", 8537645, "0c6dbf35a61502b59da0477e09aa212b0acf0ef542815eb5f357feb264dadc62"),
        new("bins_hardware_all.zip.fe7aef389313240cddb3ce645b5729f930b50ad1", 386511, "9f1dd96e755c0f3ad9f78fd1d62903d6204d7f8352ed3086370bede0c191ecb9"),
        new("steam_win64.zip.a25cd2e3913570e97c65d198cb7712ee3b465cc4", 3416767, "5deec57ef44849911e38ac2fb68e43e5bba13ac1c808ea163636699d38ea9692"),
    ];

    // The step of the third round that the package offers: "sign-in", "licenses", or "none", with
    // which the page has no third round. It is "none" in the repository; the package of a run is
    // built from a branch that names the step.
    private const string Step = "sign-in";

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

    public static DockThirdRoundStep ThirdRoundStep => StepOf(Step);

    // A word that is none of the three is refused, which the developer menu shows as a failure.
    internal static DockThirdRoundStep StepOf(string step) => step switch
    {
        "none" => DockThirdRoundStep.None,
        "sign-in" => DockThirdRoundStep.SignIn,
        "licenses" => DockThirdRoundStep.Licenses,
        _ => throw new ArgumentException("The step of the third round is none of \"none\", \"sign-in\" and \"licenses\".", nameof(step)),
    };

    public static IReadOnlyList<string> Arguments(DockTryClient client) => ["--try", .. LibraryArguments(client)];

    // The second round also takes the version, against which it judges what the client says of itself.
    public static IReadOnlyList<string> SecondRoundArguments(ClientBuildPin build, DockTryClient client) =>
        ["--second-round", .. LibraryArguments(client), "--build", build.Id];

    // The third round takes its mode, and for "licenses" when the token is overwritten.
    public static IReadOnlyList<string> ThirdRoundArguments(string mode, string? wipe, ClientBuildPin build, DockTryClient client)
    {
        IReadOnlyList<string> when = wipe is null ? [] : ["--wipe", wipe];
        return ["--third-round", mode, .. when, .. LibraryArguments(client), "--build", build.Id];
    }

    private static IReadOnlyList<string> LibraryArguments(DockTryClient client) =>
    [
        "--client",
        DockLaunchRequest.ClientFolder,
        "--library",
        string.Create(CultureInfo.InvariantCulture, $"{client.LibrarySize}:{client.LibrarySha256}"),
    ];
}
