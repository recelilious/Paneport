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
    [InlineData("other.dll", "bin/other.dll", ClientInstallRefusal.LibraryMissing)]
    [InlineData("other.dll", "bin/steamclient64.dll", ClientInstallRefusal.LibraryMissing)]
    [InlineData("steamclient64.dll", "bin/SteamClient64.dll", ClientInstallRefusal.LibraryAmbiguous)]
    [InlineData("bin/steamclient64.dll", "steamclient64.dll", ClientInstallRefusal.LibraryAmbiguous)]
    public async Task ACandidateWithoutExactlyOneLibraryIsRefused(string first, string second, ClientInstallRefusal refusal)
    {
        using var workspace = WithCandidate(new ZipBuilder().Add(first, "MZ 1").Build(), new ZipBuilder().Add(second, "MZ 2").Build());

        var result = await workspace.InstallAsync(token: Token);

        Assert.Equal((refusal, null), (result.Refusal, result.Observed));
        Assert.False(Directory.Exists(workspace.Client));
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
