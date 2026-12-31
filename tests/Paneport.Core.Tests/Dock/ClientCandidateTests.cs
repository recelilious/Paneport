// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Dock;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// S8.2.3: a build whose packages are pinned and whose unpacked files nobody knows yet, for the first
// round on the iPhone.
public sealed class ClientCandidateTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static readonly Uri s_server = new("https://updates.example.com/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static byte[] Package() =>
        new ZipBuilder().Add(ClientWorkspace.Library, ClientWorkspace.LibraryContent).Add("bin/a.dll", "MZ a").Add("text.txt", "text").Build();

    private static ClientWorkspace WithCandidate(params byte[][] packages)
    {
        var workspace = new ClientWorkspace();
        workspace.AddCandidate(ClientWorkspace.Build, packages.Length == 0 ? [Package()] : packages);
        return workspace;
    }

    // The values that a candidate gives are the ones that a pin table needs, and the build is ready with them.
    [Fact]
    public async Task ACandidateGivesTheValuesThatItsPinsNeed()
    {
        using var workspace = WithCandidate();
        using var installer = workspace.Installer();

        var result = await installer.InstallAsync(ClientWorkspace.Build, workspace.Prefix, null, Token);

        Assert.True(result.IsReady, result.Reason);
        var json = $$"""{"schema":1,"updateServer":"https://example.com/","builds":[{{ClientPinMaker.BuildOf(ClientWorkspace.Build, [("package-0.zip", Package())], ClientWorkspace.Library)}}]}""";
        Assert.Equal(Assert.Single(ClientPinReader.Read(Encoding.UTF8.GetBytes(json)).Table!.Builds).Unpacked, result.Observed!.Unpacked);
        Assert.Equal("package-0.zip", result.Observed.LibraryPackage);
        Assert.Equal(["bin/a.dll", "paneport-client.json", ClientWorkspace.Library, "text.txt"], result.Observed.Paths);
        var state = await installer.GetStateAsync(ClientWorkspace.Build, workspace.Prefix, Token);
        Assert.Equal(result.Observed.Unpacked, state.Observed!.Unpacked);
        Assert.Equal(result.Observed.Paths, state.Observed.Paths);
        Assert.False((await installer.InstallAsync(ClientWorkspace.Build, workspace.Prefix, null, Token)).Unpacked);
    }

    [Fact]
    public async Task TheCheckComparesWithWhatThisRunObserved()
    {
        using var workspace = WithCandidate();
        using var installer = workspace.Installer();
        await installer.InstallAsync(ClientWorkspace.Build, workspace.Prefix, null, Token);
        var tree = workspace.ClientTree();
        workspace.WriteInClient(ClientWorkspace.Library, "MZ changed");
        workspace.WriteInClient("version.dll", "MZ planted");

        var result = await installer.CheckAsync(ClientWorkspace.Build, workspace.Prefix, Token);

        Assert.True(result.MayStart, result.Reason);
        Assert.Equal((1, 1), (result.Repaired, result.Deleted));
        Assert.Equal(tree, workspace.ClientTree());

        await File.AppendAllTextAsync(workspace.ListOf(), "\n", Token);
        Assert.Equal(ClientInstallRefusal.NotUnpacked, (await installer.CheckAsync(ClientWorkspace.Build, workspace.Prefix, Token)).Refusal);
    }

    // Another installer stands for another run of the app: the marker and the list on storage are not
    // enough, because nothing vouches for them.
    [Fact]
    public async Task WithoutAnObservationOfThisRunTheCheckRefusesAndTheNextUnpackingStartsAgain()
    {
        using var workspace = WithCandidate();
        Assert.True((await workspace.InstallAsync(token: Token)).IsReady);

        Assert.Equal(ClientInstallRefusal.NotUnpacked, (await workspace.CheckAsync(token: Token)).Refusal);
        Assert.Equal(ClientInstallRefusal.NotUnpacked, (await workspace.StateAsync()).Refusal);
        Assert.True((await workspace.InstallAsync(token: Token)).Unpacked);
    }

    [Fact]
    public async Task AnUnpackingThatFailsGivesNoObservation()
    {
        using var workspace = WithCandidate();
        using var installer = workspace.Installer(new StoppingClientFolderFiles(stopAfter: 6));

        var result = await installer.InstallAsync(ClientWorkspace.Build, workspace.Prefix, null, Token);

        Assert.Equal((ClientInstallRefusal.StorageFailed, null), (result.Refusal, result.Observed));
        Assert.False((await installer.CheckAsync(ClientWorkspace.Build, workspace.Prefix, Token)).MayStart);
    }

    [Fact]
    public async Task APackageOfACandidateThatDoesNotMatchIsRefused()
    {
        using var workspace = WithCandidate();
        var path = Path.Combine(workspace.BuildFolder(), "package-0.zip");
        var bytes = await File.ReadAllBytesAsync(path, Token);
        bytes[^1] ^= 1;
        await File.WriteAllBytesAsync(path, bytes, Token);

        Assert.Equal(ClientInstallRefusal.PackageMismatch, (await workspace.InstallAsync(token: Token)).Refusal);
    }

    [Theory]
    [InlineData("other.dll", "bin/other.dll", null)]
    [InlineData("other.dll", "bin/steamclient64.dll", "- a file with the library's name, in package-1.zip: bin/steamclient64.dll")]
    [InlineData("bin/SteamClient64.dll", "steamclient64.dll/", "- a file with the library's name, in package-0.zip: bin/SteamClient64.dll")]
    public async Task ACandidateWithoutTheLibraryAtTheTopIsRefusedAndSaysWhereItsNameIs(string first, string second, string? place)
    {
        using var workspace = WithCandidate(
            new ZipBuilder().Add(first, "MZ 1").Build(), new ZipBuilder().Add(second, second.EndsWith('/') ? string.Empty : "MZ 2").Build());

        var result = await workspace.InstallAsync(token: Token);

        Assert.Equal((ClientInstallRefusal.LibraryMissing, null), (result.Refusal, result.Observed));
        Assert.Equal(place is null ? [] : [place], result.Details.Skip(1));
        Assert.False(Directory.Exists(workspace.Client));
    }

    // Nobody knows the names in Valve's packages before the first try. A try that ends at the first name
    // that the rules do not take would show nothing of the library.
    [Fact]
    public async Task ACandidateIsTriedWithoutTheEntriesThatRefuseAPinnedBuild()
    {
        byte[][] packages =
        [
            Package(),
            new ZipBuilder().Add("BIN\\A.dll", "MZ another").Add("..\\up.dll", "x").Add("text.txt/", string.Empty).Add("bin\\b.dll", "MZ b").Build(),
        ];
        using var workspace = WithCandidate(packages);

        var result = await workspace.InstallAsync(token: Token);

        Assert.True(result.IsReady, result.Reason);
        Assert.Equal((4, 3), (result.Files, result.LeftOut));
        Assert.Equal(
            ["bin/a.dll=MZ a", "bin/b.dll=MZ b", $"{ClientWorkspace.Library}={ClientWorkspace.LibraryContent}", "text.txt=text"], workspace.ClientTree());
        string[] entries =
        [
            "- another file or folder has this name, in package-1.zip: BIN\\A.dll",
            "- a name that is not allowed, in package-1.zip: ..\\up.dll",
            "- another file or folder has this name, in package-1.zip: text.txt/",
        ];
        Assert.Equal(["Left out of this try. A build that is pinned is refused for each of these:", .. entries], result.Details.Skip(1));

        // The same packages with pins.
        using var pinned = new ClientWorkspace();
        pinned.AddBuild(ClientWorkspace.Build, ClientWorkspace.LibraryContent, packages);
        result = await pinned.InstallAsync(token: Token);
        Assert.Equal(ClientInstallRefusal.NameClash, result.Refusal);
        Assert.Equal(entries, result.Details.Skip(1));
        Assert.False(Directory.Exists(pinned.Client));
    }

    [Fact]
    public async Task ACandidateWhoseLibraryIsRefusedIsRefusedForThat()
    {
        const uint UnixLink = 0xA000u << 16;
        using var workspace = WithCandidate(new ZipBuilder().Add("bin/a.dll", "MZ a").Add(ClientWorkspace.Library, "target", UnixLink).Build());

        var result = await workspace.InstallAsync(token: Token);

        Assert.Equal(ClientInstallRefusal.SpecialFile, result.Refusal);
        Assert.Equal([$"- a link or another special file, in package-0.zip: {ClientWorkspace.Library}"], result.Details.Skip(1));
        Assert.False(Directory.Exists(workspace.Client));
    }

    // Valve's packages may hold older copies of the library for other programs. The Dock host loads the
    // one at the top by its path, so the others change nothing, and the record of the try names them.
    [Theory]
    [InlineData("steamclient64.dll", "bin/SteamClient64.dll", "package-0.zip")]
    [InlineData("bin/SteamClient64.dll", "steamclient64.dll", "package-1.zip")]
    public async Task ACandidateTakesTheLibraryAtTheTopWhereAnotherFileHasItsName(string first, string second, string package)
    {
        using var workspace = WithCandidate(new ZipBuilder().Add(first, "MZ " + first).Build(), new ZipBuilder().Add(second, "MZ " + second).Build());

        var result = await workspace.InstallAsync(token: Token);

        Assert.True(result.IsReady, result.Reason);
        Assert.Equal(package, result.Observed!.LibraryPackage);
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("MZ steamclient64.dll"u8)), result.Observed.Unpacked.Library.Sha256);
        Assert.Equal(
            [$"- a file with the library's name, in {(package == "package-0.zip" ? "package-1.zip" : "package-0.zip")}: bin/SteamClient64.dll"],
            result.Details.Skip(1));
    }

    [Fact]
    public void ACandidateKeepsTheRulesOfThePinTable()
    {
        var good = new ClientPackagePin("p.zip", 10, Hash);
        Assert.True(ClientBuildPin.CreateCandidate("b", [good]).IsCandidate);

        Assert.Throws<ArgumentException>(() => ClientBuildPin.CreateCandidate("../b", [good]));
        Assert.Throws<ArgumentException>(() => ClientBuildPin.CreateCandidate("b", []));
        foreach (var bad in new[]
        {
            good with { File = "../p.zip" }, good with { File = "P.ZIP" }, good with { Size = 0 },
            good with { Size = ClientPinReader.MaxPackageSize + 1 }, good with { Sha256 = "abc" },
        })
        {
            Assert.Throws<ArgumentException>(() => ClientBuildPin.CreateCandidate("b", [good, bad]));
        }
    }

    [Fact]
    public void ATableForACandidateHoldsNothingElse()
    {
        var candidate = ClientBuildPin.CreateCandidate("b", [new ClientPackagePin("p.zip", 10, Hash)]);

        Assert.Same(candidate, Assert.Single(ClientPinTable.ForCandidate(s_server, candidate).Builds));
        Assert.Throws<ArgumentException>(() => ClientPinTable.ForCandidate(new Uri("http://updates.example.com/"), candidate));
        Assert.Throws<ArgumentException>(() => ClientPinTable.ForCandidate(
            s_server, new ClientBuildPin("b", candidate.Packages, new ClientLibraryPin(ClientLibraryPin.RequiredFile, 1, Hash), Hash)));
        Assert.DoesNotContain(ClientPins.LoadShipped().TableOrEmpty.Builds, build => build.IsCandidate);
    }
}
