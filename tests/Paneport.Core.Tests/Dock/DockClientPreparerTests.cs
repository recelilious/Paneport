// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Dock;
using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// What the launch flow and the first try do with the installer (docs/design/dock-host.md section 7.2),
// over package files made in the test.
public sealed class DockClientPreparerTests : IDisposable
{
    private readonly ClientWorkspace _workspace = ClientWorkspace.WithStandardBuild();

    public void Dispose() => _workspace.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ABuildIsUnpackedOnceAndCheckedBeforeEverySession()
    {
        using var installer = _workspace.Installer();
        var preparer = new DockClientPreparer(installer);

        Assert.Equal(DockClientOutcome.Ready, await PrepareAsync(preparer));
        Assert.Equal(ClientWorkspace.StandardTree, _workspace.ClientTree());

        // The second session's check puts a changed program right and deletes a planted one.
        _workspace.WriteInClient("bin/helper.dll", "MZ changed");
        _workspace.WriteInClient("planted.dll", "MZ planted");
        Assert.Equal(DockClientOutcome.Ready, await PrepareAsync(preparer));
        Assert.Equal(ClientWorkspace.StandardTree, _workspace.ClientTree());
    }

    [Fact]
    public async Task APackageThatIsMissingOrChangedIsAFaultOfThePackages()
    {
        using var installer = _workspace.Installer();
        var preparer = new DockClientPreparer(installer);
        var package = Path.Combine(_workspace.BuildFolder(), "package-0.zip");
        var bytes = await File.ReadAllBytesAsync(package, Token);

        bytes[^1] ^= 1;
        await File.WriteAllBytesAsync(package, bytes, Token);
        Assert.Equal(DockClientOutcome.PackagesUnusable, await PrepareAsync(preparer));

        File.Delete(package);
        Assert.Equal(DockClientOutcome.PackageMissing, await PrepareAsync(preparer));
        Assert.False(Directory.Exists(_workspace.Client));
    }

    [Fact]
    public async Task APrefixThatTheAppDidNotMakeIsAnotherFault()
    {
        using var workspace = new ClientWorkspace(managed: false);
        workspace.AddStandardBuild();
        using var installer = workspace.Installer();

        Assert.Equal(
            DockClientOutcome.Failed,
            await new DockClientPreparer(installer).PrepareAsync(ClientWorkspace.Build, workspace.Prefix, Token));
    }

    [Fact]
    public void EachRefusalHasItsOutcome()
    {
        ClientInstallRefusal[] others =
        [
            ClientInstallRefusal.NoSupportedBuild,
            ClientInstallRefusal.UnknownBuild,
            ClientInstallRefusal.NotAPrefix,
            ClientInstallRefusal.PrefixNotManaged,
            ClientInstallRefusal.DriveElsewhere,
            ClientInstallRefusal.AmbiguousFolder,
            ClientInstallRefusal.NotUnpacked,
            ClientInstallRefusal.LinkInTheWay,
            ClientInstallRefusal.PlaceTaken,
            ClientInstallRefusal.StorageFailed,
        ];

        // A refusal that is added later has to be put on one side here.
        Assert.All(Enum.GetValues<ClientInstallRefusal>(), refusal => Assert.Equal(
            others.Contains(refusal) ? DockClientOutcome.Failed : refusal switch
            {
                ClientInstallRefusal.PackageMissing => DockClientOutcome.PackageMissing,
                ClientInstallRefusal.PackageMismatch or ClientInstallRefusal.PackageUnreadable => DockClientOutcome.PackagesUnusable,
                _ => DockClientOutcome.ContentNotSupported,
            },
            DockClientPreparer.OutcomeOf(refusal)));
    }

    [Theory]
    [InlineData(null, null, "install check")]
    [InlineData(ClientInstallRefusal.LinkInTheWay, null, "install check")]
    [InlineData(ClientInstallRefusal.NotUnpacked, null, "install check install check")]
    [InlineData(ClientInstallRefusal.NotUnpacked, ClientInstallRefusal.NotUnpacked, "install check install check")]
    public async Task OnlyACheckThatFindsNothingUnpackedIsRepeatedAndOnlyOnce(
        ClientInstallRefusal? first, ClientInstallRefusal? second, string expected)
    {
        var calls = new List<string>();
        var (_, check) = await DockClientPreparer.MakeReadyAsync(
            () =>
            {
                calls.Add("install");
                return Task.FromResult(new ClientInstallResult(null, true, 1, 0, null, string.Empty));
            },
            () =>
            {
                var refusal = calls.Contains("check") ? second : first;
                calls.Add("check");
                return Task.FromResult(new ClientCheckResult(refusal, 0, 0, 0, 0, string.Empty));
            });

        Assert.Equal(expected, string.Join(' ', calls));
        Assert.Equal(calls.Count > 2 ? second : first, check!.Refusal);
    }

    [Fact]
    public async Task ACandidateIsUnpackedAndCheckedByOneInstallerWhichSaysWhatItFound()
    {
        using var workspace = new ClientWorkspace();
        workspace.AddCandidate(
            "17",
            new ZipBuilder().Add("Resource/Text.txt", "text").Build(),
            new ZipBuilder().Add("SteamClient64.dll", ClientWorkspace.LibraryContent).Build());
        using var installer = workspace.Installer();
        var unpacker = new DockTryUnpacker(installer);

        var result = await unpacker.UnpackAsync(workspace.Table().Current!, workspace.Prefix, Token);

        var client = Assert.IsType<DockTryClient>(result.Client);
        Assert.StartsWith("Entries of the packages: 2; ", Assert.Single(result.Details), StringComparison.Ordinal);
        Assert.Equal("package-1.zip", client.LibraryPackage);
        Assert.Equal(ClientWorkspace.LibraryContent.Length, client.LibrarySize);
        Assert.Equal(Hash(System.Text.Encoding.UTF8.GetBytes(ClientWorkspace.LibraryContent)), client.LibrarySha256);
        Assert.Equal(Hash(await File.ReadAllBytesAsync(workspace.ListOf("17"), Token)), client.ListSha256);

        // Nothing that the installer wrote counts as left over, its marker included, and other files do.
        Assert.Empty(DockTryLeftovers.Find(workspace.Client, client.Files, new PersonalDataRedactor([]), PrefixKnownNames.None));
        workspace.WriteInClient("logs/new.txt", "new");
        Assert.Equal(["logs/new.txt"], DockTryLeftovers.Find(workspace.Client, client.Files, new PersonalDataRedactor([]), PrefixKnownNames.None));
    }

    [Fact]
    public async Task ACandidateThatCannotBeUnpackedGivesTheReason()
    {
        using var workspace = new ClientWorkspace();
        workspace.AddCandidate("17", new ZipBuilder().Add("bin/steamclient64.dll", "MZ other").Build());
        using var installer = workspace.Installer();

        var result = await new DockTryUnpacker(installer).UnpackAsync(workspace.Table().Current!, workspace.Prefix, Token);

        Assert.Null(result.Client);
        Assert.Equal(ClientInstallTexts.Describe(ClientInstallRefusal.LibraryMissing), result.Problem);
        Assert.Equal(
            [
                "Entries of the packages: 1; with a backslash in the name 0, in another spelling 0, the same file again 0",
                "- a file with the library's name, in package-0.zip: bin/steamclient64.dll",
            ],
            result.Details);
    }

    private Task<DockClientOutcome> PrepareAsync(DockClientPreparer preparer) =>
        preparer.PrepareAsync(ClientWorkspace.Build, _workspace.Prefix, Token);

    private static string Hash(byte[] bytes) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
}
