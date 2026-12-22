// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.IO.Compression;
using System.Text;
using Paneport.Core.Dock;
using Paneport.Core.Tests.Downloads;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// S8.2.3: unpacking a client build into a prefix. The packages are zip files made here; there is no
// network and no file of Valve's.
public sealed class ClientInstallerTests
{
    private const uint UnixLink = 0xA1FF;
    private const uint UnixFile = 0x81A4;
    private const uint UnixFolder = 0x41ED;
    private const uint UnixPipe = 0x1180;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // One package that holds the library and the given entries is refused, and the client folder is not made.
    private static async Task AssertRefusedAsync(ClientInstallRefusal refusal, byte[] package)
    {
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(ClientWorkspace.Build, ClientWorkspace.LibraryContent, package);

        var result = await workspace.InstallAsync(token: Token);

        Assert.Equal(refusal, result.Refusal);
        Assert.False(result.IsReady);
        Assert.False(Directory.Exists(workspace.Client));
        Assert.False(Directory.Exists(workspace.Staging));
        Assert.False(File.Exists(workspace.ListOf()));
        Assert.Equal(["default"], Directory.GetFileSystemEntries(workspace.PrefixesFolder).Select(Path.GetFileName));
    }

    private static ZipBuilder WithLibrary() => new ZipBuilder().Add(ClientWorkspace.Library, ClientWorkspace.LibraryContent);

    [Fact]
    public async Task PackagesAreUnpackedAndTheBuildIsReady()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        Assert.Equal(ClientInstallRefusal.NotUnpacked, (await workspace.StateAsync()).Refusal);

        var result = await workspace.InstallAsync(files: new PhysicalClientFolderFiles(), token: Token);

        Assert.True(result.IsReady, result.Reason);
        Assert.True(result.Unpacked);
        Assert.Equal(4, result.Files);
        Assert.Equal(ClientWorkspace.StandardTree, workspace.ClientTree());
        Assert.True(Directory.Exists(workspace.InClient("empty")));
        Assert.False(Directory.Exists(workspace.Staging));
        Assert.True((await workspace.StateAsync()).IsReady);
    }

    [Fact]
    public async Task TheListHoldsEveryFileWithSizeAndHashAndLiesOutsideThePrefix()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        await workspace.InstallAsync(token: Token);

        var list = ClientFileList.TryParse(await File.ReadAllBytesAsync(workspace.ListOf(), Token));

        Assert.NotNull(list);
        Assert.Equal(ClientWorkspace.StandardTree.Select(line => line.Split('=')[0]), list.Files.Select(file => file.Path));
        Assert.All(list.Files, file => Assert.Equal(new FileInfo(workspace.InClient(file.Path)).Length, file.Size));
        Assert.All(list.Files, file => Assert.Equal(
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(workspace.InClient(file.Path)))), file.Sha256));
        Assert.DoesNotContain(workspace.Prefix, workspace.ListOf(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task BothChangedStorageFoldersAreMarkedAgain()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();

        await workspace.InstallAsync(token: Token);

        Assert.Equal(2, workspace.Marks.Marks.Count);
        Assert.True(workspace.Marks.IsExcluded(workspace.PrefixesFolder));
    }

    [Fact]
    public async Task ABuildThatIsReadyIsNotUnpackedAgain()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        await workspace.InstallAsync(token: Token);
        var files = new StoppingClientFolderFiles();

        var result = await workspace.InstallAsync(files: files, token: Token);

        Assert.True(result.IsReady);
        Assert.False(result.Unpacked);
        Assert.Empty(files.Steps);
    }

    [Fact]
    public async Task AskingForTheStateChangesNothing()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        var before = workspace.Everything();

        Assert.False((await workspace.StateAsync()).IsReady);

        Assert.Equal(before, workspace.Everything());
        await workspace.InstallAsync(token: Token);
        before = workspace.Everything();

        Assert.True((await workspace.StateAsync()).IsReady);

        Assert.Equal(before, workspace.Everything());
    }

    [Fact]
    public async Task AnEmptyTableHasNoSupportedBuild()
    {
        using var workspace = new ClientWorkspace();

        Assert.Equal(ClientInstallRefusal.NoSupportedBuild, (await workspace.InstallAsync(token: Token)).Refusal);
        Assert.Equal(ClientInstallRefusal.NoSupportedBuild, (await workspace.CheckAsync(token: Token)).Refusal);
        Assert.Equal(ClientInstallRefusal.NoSupportedBuild, (await workspace.StateAsync()).Refusal);
    }

    [Fact]
    public async Task AnUnknownBuildIsRefusedAndItsNameIsNotLogged()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();

        var result = await workspace.InstallAsync("../secret name", token: Token);

        Assert.Equal(ClientInstallRefusal.UnknownBuild, result.Refusal);
        Assert.DoesNotContain(workspace.Log.Lines, line => line.Message.Contains("secret", StringComparison.Ordinal));
    }

    // The prefix.
    [Fact]
    public async Task AMissingPrefixIsRefusedAndNothingIsCreated()
    {
        using var workspace = new ClientWorkspace(managed: false);
        workspace.AddStandardBuild();
        var before = workspace.Everything();

        var result = await workspace.InstallAsync(token: Token);

        Assert.Equal(ClientInstallRefusal.PrefixNotManaged, result.Refusal);
        Assert.Equal(before, workspace.Everything());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not a marker")]
    [InlineData("""{ "schema": 1 }""")]
    public async Task APrefixThatTheInstallerDidNotMakeIsRefusedAndNothingIsCreated(string? marker)
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        var path = Path.Combine(workspace.Prefix, "paneport-template.json");
        File.Delete(path);
        if (marker is not null)
        {
            await File.WriteAllTextAsync(path, marker, Token);
        }

        var before = workspace.Everything();

        Assert.Equal(ClientInstallRefusal.PrefixNotManaged, (await workspace.InstallAsync(token: Token)).Refusal);
        Assert.Equal(ClientInstallRefusal.PrefixNotManaged, (await workspace.CheckAsync(token: Token)).Refusal);
        Assert.Equal(before, workspace.Everything());
    }

    [Fact]
    public async Task AFolderThatIsNoPrefixIsRefused()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        using var installer = workspace.Installer();
        foreach (var folder in new[]
        {
            workspace.Container,
            workspace.PrefixesFolder,
            Path.Combine(workspace.PrefixesFolder, ".staging-default"),
            Path.Combine(workspace.Prefix, "drive_c"),
            Path.Combine(workspace.PrefixesFolder, "..", "library"),
        })
        {
            Assert.Equal(ClientInstallRefusal.NotAPrefix, (await installer.InstallAsync(ClientWorkspace.Build, folder, null, Token)).Refusal);
        }
    }

    [Theory]
    [InlineData("Steam")]
    [InlineData("/drive_c/Steam")]
    [InlineData("drive_c/../Steam")]
    [InlineData("drive_c\\Steam")]
    [InlineData("C:/Steam")]
    [InlineData("drive_c/steamapps")]
    [InlineData("drive_c/UserData/Steam")]
    public void AClientFolderThatIsNoPlainRelativePathIsRefused(string folder)
    {
        using var workspace = new ClientWorkspace();

        Assert.Throws<ArgumentException>(() => new ClientInstaller(workspace.Table(), workspace.Container, workspace.Marks, workspace.Log, folder));
    }

    // The packages.
    [Fact]
    public async Task AMissingPackageIsRefused()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        File.Delete(Path.Combine(workspace.BuildFolder(), "package-1.zip"));

        Assert.Equal(ClientInstallRefusal.PackageMissing, (await workspace.InstallAsync(token: Token)).Refusal);
        Assert.False(Directory.Exists(workspace.Client));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APackageThatChangedSinceItsDownloadIsRefused(bool sameSize)
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        var path = Path.Combine(workspace.BuildFolder(), "package-0.zip");
        var bytes = await File.ReadAllBytesAsync(path, Token);
        bytes[^1] ^= 1;
        await File.WriteAllBytesAsync(path, sameSize ? bytes : [.. bytes, 0], Token);

        Assert.Equal(ClientInstallRefusal.PackageMismatch, (await workspace.InstallAsync(token: Token)).Refusal);
        Assert.False(Directory.Exists(workspace.Client));
    }

    [Fact]
    public Task APackageThatIsNoZipIsRefused() =>
        AssertRefusedAsync(ClientInstallRefusal.PackageUnreadable, Encoding.UTF8.GetBytes("This is no zip file at all, whatever its pin says."));

    [Theory]
    [InlineData("/absolute.dll")]
    [InlineData("//server/share.dll")]
    [InlineData("../up.dll")]
    [InlineData("bin/../../up.dll")]
    [InlineData("bin/..")]
    [InlineData("./here.dll")]
    [InlineData("bin//twice.dll")]
    [InlineData("C:/drive.dll")]
    [InlineData("C:drive.dll")]
    [InlineData("file.dll:stream")]
    [InlineData("bin\\back.dll")]
    [InlineData("..\\up.dll")]
    [InlineData("\\absolute.dll")]
    [InlineData("dot.")]
    [InlineData("space ")]
    [InlineData("folder./file.dll")]
    [InlineData("folder /file.dll")]
    [InlineData("NUL")]
    [InlineData("con.dll")]
    [InlineData("bin/Aux.txt")]
    [InlineData("com1")]
    [InlineData("LPT9.log")]
    [InlineData("what?.dll")]
    [InlineData("star*.dll")]
    [InlineData("line\nbreak.dll")]
    [InlineData("/")]
    [InlineData("../")]
    [InlineData("steam.exe.")]
    [InlineData("paneport-client.json")]
    [InlineData("Paneport-Client.JSON")]
    public Task AnUnsafeNameRefusesThePackage(string name) =>
        AssertRefusedAsync(ClientInstallRefusal.UnsafeName, WithLibrary().Add(name, name.EndsWith('/') ? string.Empty : "x").Build());

    [Theory]
    [InlineData("a.dll", "a.dll")]
    [InlineData("a.dll", "A.DLL")]
    [InlineData("bin/a.dll", "bin/A.dll")]
    [InlineData("bin/a.dll", "Bin/b.dll")]
    [InlineData("bin/", "BIN/")]
    [InlineData("a", "a/b.dll")]
    [InlineData("a/b.dll", "a")]
    [InlineData("a", "a/")]
    public async Task TwoEntriesThatClashRefuseThePackageAndTheBuild(string first, string second)
    {
        static string contentOf(string name) => name.EndsWith('/') ? string.Empty : "x";

        await AssertRefusedAsync(
            ClientInstallRefusal.NameClash, WithLibrary().Add(first, contentOf(first)).Add(second, contentOf(second)).Build());

        // The same across two packages.
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(
            ClientWorkspace.Build,
            ClientWorkspace.LibraryContent,
            WithLibrary().Add(first, contentOf(first)).Build(),
            new ZipBuilder().Add(second, contentOf(second)).Build());

        Assert.Equal(ClientInstallRefusal.NameClash, (await workspace.InstallAsync(token: Token)).Refusal);
    }

    [Fact]
    public async Task TheSameFolderInTwoPackagesIsNoClash()
    {
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(
            ClientWorkspace.Build,
            ClientWorkspace.LibraryContent,
            WithLibrary().Add("bin/", string.Empty).Add("bin/a.dll", "MZ a").Build(),
            new ZipBuilder().Add("bin/", string.Empty).Add("bin/b.dll", "MZ b").Build());

        Assert.True((await workspace.InstallAsync(token: Token)).IsReady);
    }

    [Theory]
    [InlineData("link.dll", UnixLink << 16)]
    [InlineData("pipe", UnixPipe << 16)]
    [InlineData("folder-without-slash", UnixFolder << 16)]
    [InlineData("folder/", UnixLink << 16)]
    [InlineData("reparse.dll", 0x400u)]
    public Task ALinkOrAnotherSpecialFileRefusesThePackage(string name, uint attributes) =>
        AssertRefusedAsync(ClientInstallRefusal.SpecialFile, WithLibrary().Add(name, name.EndsWith('/') ? string.Empty : "target", attributes).Build());

    [Fact]
    public async Task OrdinaryUnixAttributesAreAccepted()
    {
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(
            ClientWorkspace.Build,
            ClientWorkspace.LibraryContent,
            WithLibrary().AddUnix("bin/", string.Empty, UnixFolder).AddUnix("bin/a.dll", "MZ a", UnixFile).Build());

        Assert.True((await workspace.InstallAsync(token: Token)).IsReady);
    }

    // The library comes first in a build of its own package, so that the damaged entry is alone in its zip.
    [Theory]
    [InlineData(4000u, CompressionLevel.Optimal)]
    [InlineData(4000u, CompressionLevel.NoCompression)]
    [InlineData(6000u, CompressionLevel.Optimal)]
    [InlineData(6000u, CompressionLevel.NoCompression)]
    public async Task AnEntryWhoseSizeIsNotTheOneInItsHeaderRefusesThePackage(uint stated, CompressionLevel level)
    {
        using var workspace = new ClientWorkspace();
        var content = new byte[5000];
        new Random(1).NextBytes(content);
        workspace.AddBuild(
            ClientWorkspace.Build,
            ClientWorkspace.LibraryContent,
            WithLibrary().Build(),
            new ZipBuilder().Add("a.dll", content, level: level).BuildWithStatedSize(stated));

        Assert.Equal(ClientInstallRefusal.DamagedEntry, (await workspace.InstallAsync(token: Token)).Refusal);
        Assert.False(Directory.Exists(workspace.Client));
    }

    [Fact]
    public async Task AnEntryWhoseChecksumDiffersRefusesThePackage()
    {
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(
            ClientWorkspace.Build,
            ClientWorkspace.LibraryContent,
            WithLibrary().Build(),
            new ZipBuilder().Add("a.dll", "MZ a").BuildWithStatedChecksum(1));

        Assert.Equal(ClientInstallRefusal.DamagedEntry, (await workspace.InstallAsync(token: Token)).Refusal);
    }

    [Fact]
    public Task AFolderWithContentRefusesThePackage() =>
        AssertRefusedAsync(ClientInstallRefusal.DamagedEntry, new ZipBuilder().Add("bin/", string.Empty).BuildWithStatedSize(5));

    [Fact]
    public async Task ATotalAboveTheLimitRefusesTheBuildBeforeThePackageIsUnpacked()
    {
        // Each of the two states a little more than half of the limit, and holds next to nothing.
        const uint Stated = (uint)(ClientInstaller.MaxUnpackedBytes / 2) + 1;
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(
            ClientWorkspace.Build,
            ClientWorkspace.LibraryContent,
            WithLibrary().Build(),
            new ZipBuilder().Add("a.bin", "a").BuildWithStatedSize((uint)ClientInstaller.MaxUnpackedBytes));
        var files = new StoppingClientFolderFiles();

        Assert.Equal(ClientInstallRefusal.TooLarge, (await workspace.InstallAsync(files: files, token: Token)).Refusal);
        Assert.DoesNotContain(files.Steps, step => step.Path.EndsWith("a.bin", StringComparison.Ordinal));

        var claims = new ClientPathClaims();
        using var one = OpenAlone(workspace, new ZipBuilder().Add("one", "a").BuildWithStatedSize(Stated));
        using var two = OpenAlone(workspace, new ZipBuilder().Add("two", "a").BuildWithStatedSize(Stated));
        var plan = one.ReadPlan(claims, 0, 0);
        var refused = Assert.Throws<ClientInstallRefusedException>(() => two.ReadPlan(claims, plan.EntryCount, plan.BytesSoFar));
        Assert.Equal(ClientInstallRefusal.TooLarge, refused.Refusal);
    }

    private static ClientPackageReader OpenAlone(ClientWorkspace workspace, byte[] zip)
    {
        var id = "alone-" + Guid.NewGuid().ToString("N");
        workspace.AddBuild(id, "x", zip);
        var table = workspace.Table();
        var pin = table.FindBuild(id)!.Packages[0];
        return ClientPackageReader.Open(
            new PhysicalClientFolderFiles(), new ClientPackageVerifier(table), id, pin, Path.Combine(workspace.BuildFolder(id), pin.File), null, Token);
    }

    [Theory]
    [InlineData(ClientInstaller.MaxEntries, true)]
    [InlineData(ClientInstaller.MaxEntries + 1, false)]
    public void TheNumberOfEntriesIsLimited(int count, bool allowed)
    {
        using var workspace = new ClientWorkspace();
        var zip = new ZipBuilder();
        for (var i = 0; i < count; i++)
        {
            zip.Add($"f{i}", []);
        }

        using var package = OpenAlone(workspace, zip.Build());
        var refused = Record.Exception(() => package.ReadPlan(new ClientPathClaims(), 0, 0)) as ClientInstallRefusedException;

        Assert.Equal(allowed ? null : ClientInstallRefusal.TooLarge, refused?.Refusal);
    }

    [Fact]
    public async Task TheProgramsThatNeverRunAreLeftOutWhereverTheyAre()
    {
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(
            ClientWorkspace.Build,
            ClientWorkspace.LibraryContent,
            WithLibrary()
                .Add("steam.exe", "MZ steam")
                .Add("bin/STEAM.EXE", "MZ steam")
                .Add("bin/cef/SteamWebHelper.exe", "MZ helper")
                .Add("bin/steam.exe.txt", "text")
                .Build());

        var result = await workspace.InstallAsync(token: Token);

        Assert.True(result.IsReady, result.Reason);
        Assert.Equal(3, result.LeftOut);
        Assert.Equal(["bin/steam.exe.txt=text", $"{ClientWorkspace.Library}={ClientWorkspace.LibraryContent}"], workspace.ClientTree());
    }

    [Fact]
    public async Task EntriesUnderTheClientsOwnFoldersAreLeftOut()
    {
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(
            ClientWorkspace.Build,
            ClientWorkspace.LibraryContent,
            WithLibrary().Add("userdata/1/remote/save.dat", "package").Add("SteamApps/", string.Empty).Add("bin/userdata/kept.txt", "kept").Build());
        workspace.WriteOwnFiles();

        var result = await workspace.InstallAsync(token: Token);

        Assert.True(result.IsReady, result.Reason);
        Assert.Equal(2, result.LeftOut);
        Assert.Contains("userdata/1/remote/save.dat=save", workspace.ClientTree());
        Assert.Contains("bin/userdata/kept.txt=kept", workspace.ClientTree());
    }

    // The library.
    [Fact]
    public async Task AChangedLibraryRefusesTheBuild()
    {
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(ClientWorkspace.Build, "MZ another library !!", WithLibrary().Build());

        Assert.Equal(ClientInstallRefusal.LibraryMismatch, (await workspace.InstallAsync(token: Token)).Refusal);
        Assert.False(Directory.Exists(workspace.Client));
        Assert.False(File.Exists(workspace.ListOf()));
    }

    [Fact]
    public async Task ALibraryOfAnotherSizeRefusesTheBuild()
    {
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(ClientWorkspace.Build, "short", WithLibrary().Build());

        Assert.Equal(ClientInstallRefusal.LibraryMismatch, (await workspace.InstallAsync(token: Token)).Refusal);
    }

    [Fact]
    public Task ABuildWithoutTheLibraryAtTheTopIsRefused() =>
        AssertRefusedAsync(ClientInstallRefusal.LibraryMissing, new ZipBuilder().Add("bin/" + ClientWorkspace.Library, ClientWorkspace.LibraryContent).Build());

    // What stays and what goes.
    [Fact]
    public async Task TheClientsOwnFilesStayAndTheOldBuildsFilesGo()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        AddSecondBuild(workspace);
        await workspace.InstallAsync(token: Token);
        workspace.WriteOwnFiles();

        var result = await workspace.InstallAsync("build-2", token: Token);

        Assert.True(result.IsReady, result.Reason);
        Assert.Equal(SecondTree, workspace.ClientTree());
        Assert.True((await workspace.StateAsync("build-2")).IsReady);
        Assert.Equal(ClientInstallRefusal.NotUnpacked, (await workspace.StateAsync()).Refusal);
    }

    [Fact]
    public async Task ABuildCanGoBackToAnEarlierOne()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        AddSecondBuild(workspace);
        await workspace.InstallAsync("build-2", token: Token);

        Assert.True((await workspace.InstallAsync(token: Token)).Unpacked);

        Assert.Equal(ClientWorkspace.StandardTree, workspace.ClientTree());
    }

    [Fact]
    public async Task AClientFolderInAnotherCaseIsUsed()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        var folder = Path.Combine(workspace.Prefix, "drive_c", "PROGRAM FILES (X86)", "steam");
        Directory.CreateDirectory(Path.Combine(folder, "BIN"));
        await File.WriteAllTextAsync(Path.Combine(folder, "BIN", "own.txt"), "own", Token);

        Assert.True((await workspace.InstallAsync(token: Token)).IsReady);

        Assert.Equal(["PROGRAM FILES (X86)"], Directory.GetFileSystemEntries(Path.Combine(workspace.Prefix, "drive_c")).Select(Path.GetFileName));
        Assert.Equal(["steam"], Directory.GetFileSystemEntries(Path.GetDirectoryName(folder)!).Select(Path.GetFileName));
        Assert.Contains("BIN/helper.dll=MZ helper 1", ClientWorkspace.TreeOf(folder));
        Assert.Contains("BIN/own.txt=own", ClientWorkspace.TreeOf(folder));
        Assert.True((await workspace.CheckAsync(token: Token)).MayStart);
    }

    [Theory]
    [InlineData("steamclient64.dll/x")]
    [InlineData("paneport-client.json/x")]
    [InlineData("resource")]
    [InlineData("empty")]
    public async Task SomethingElseInAFilesPlaceRefusesAndChangesNothing(string own)
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        workspace.WriteInClient(own, "own");
        var before = workspace.Everything();

        Assert.Equal(ClientInstallRefusal.PlaceTaken, (await workspace.InstallAsync(token: Token)).Refusal);
        Assert.Equal(before, workspace.Everything());
    }

    [Fact]
    public async Task AFileWhereTheClientFolderBelongsRefuses()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        Directory.CreateDirectory(workspace.ProgramFiles);
        await File.WriteAllTextAsync(workspace.Client, "own", Token);

        Assert.Equal(ClientInstallRefusal.PlaceTaken, (await workspace.InstallAsync(token: Token)).Refusal);
        Assert.Equal("own", await File.ReadAllTextAsync(workspace.Client, Token));
    }

    [Theory]
    [InlineData("marker")]
    [InlineData("list")]
    [InlineData("both")]
    public async Task ALostOrChangedMarkerOrListMeansThatTheBuildIsUnpackedAgain(string what)
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        await workspace.InstallAsync(token: Token);
        if (what is "marker" or "both")
        {
            await File.WriteAllTextAsync(workspace.Marker, """{"schema":1,"build":"build-1"}""", Token);
        }

        if (what is "list" or "both")
        {
            await File.AppendAllTextAsync(workspace.ListOf(), " ", Token);
        }

        Assert.Equal(ClientInstallRefusal.NotUnpacked, (await workspace.StateAsync()).Refusal);
        Assert.Equal(ClientInstallRefusal.NotUnpacked, (await workspace.CheckAsync(token: Token)).Refusal);
        Assert.True((await workspace.InstallAsync(token: Token)).Unpacked);
        Assert.Equal(ClientWorkspace.StandardTree, workspace.ClientTree());
    }

    // The order of the steps, and a stop at each of them.
    [Fact]
    public async Task TheMarkerGoesFirstThenTheOldFilesAndTheListAndTheMarkerComeLast()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        AddSecondBuild(workspace);
        await workspace.InstallAsync(token: Token);
        var files = new StoppingClientFolderFiles();

        await workspace.InstallAsync("build-2", files, token: Token);

        var steps = files.Steps
            .Where(step => !step.Path.StartsWith(workspace.Staging, StringComparison.Ordinal) && step.Operation is "move" or "delete")
            .Select(step => $"{step.Operation} {Path.GetFileName(step.Path)}")
            .ToList();
        Assert.Equal("delete paneport-client.json", steps[0]);
        Assert.Equal(
            ["delete helper.dll", "delete only-in-1.dll", "delete steamclient64.dll", "delete text.txt"],
            ClientWorkspace.Sorted(steps[1..5]));
        Assert.Equal(["move new.dll", "move steamclient64.dll", "move text.txt"], ClientWorkspace.Sorted(steps[5..8]));
        Assert.Equal(["move ~unpacked-files.json", "move paneport-client.json"], steps[8..]);
    }

    [Fact]
    public async Task AStopAfterAnyStepIsRepairedByTheNextCallAndLosesNoFileOfTheClient()
    {
        using var whole = await WithBuildOneAndOwnFilesAsync();
        var all = new StoppingClientFolderFiles();
        Assert.True((await whole.InstallAsync("build-2", all, token: Token)).IsReady);
        var stoppedInPlace = 0;

        await Parallel.ForEachAsync(Enumerable.Range(0, all.Steps.Count), Token, async (steps, token) =>
        {
            using var workspace = await WithBuildOneAndOwnFilesAsync();
            var files = new StoppingClientFolderFiles(steps);

            var result = await workspace.InstallAsync("build-2", files, token: token);

            Assert.True(files.Stopped);
            Assert.Subset(workspace.ClientTree().ToHashSet(StringComparer.Ordinal), ClientWorkspace.OwnFiles.ToHashSet(StringComparer.Ordinal));
            var first = await workspace.StateAsync();
            var second = await workspace.StateAsync("build-2");
            Assert.Equal(result.IsReady ? null : ClientInstallRefusal.StorageFailed, result.Refusal);
            Assert.Equal(result.IsReady, second.IsReady);
            if (first.IsReady)
            {
                Assert.Equal(ClientWorkspace.Sorted([.. ClientWorkspace.StandardTree, .. ClientWorkspace.OwnFiles]), workspace.ClientTree());
            }
            else if (!second.IsReady)
            {
                Interlocked.Increment(ref stoppedInPlace);
                Assert.Equal(ClientInstallRefusal.NotUnpacked, (await workspace.CheckAsync("build-2", token: token)).Refusal);
            }

            Assert.True((await workspace.InstallAsync("build-2", token: token)).IsReady);
            Assert.Equal(SecondTree, workspace.ClientTree());
            Assert.False(Directory.Exists(workspace.Staging));
        });

        // Four deletions, three moves, and the writing and moving of the list and of the marker.
        Assert.True(stoppedInPlace >= 13, $"Only {stoppedInPlace} stops while the client folder changed.");
    }

    [Fact]
    public async Task AFirstUnpackingThatStopsAfterAnyStepIsRepairedByTheNextCall()
    {
        using var whole = ClientWorkspace.WithStandardBuild();
        var all = new StoppingClientFolderFiles();
        Assert.True((await whole.InstallAsync(files: all, token: Token)).IsReady);

        await Parallel.ForEachAsync(Enumerable.Range(0, all.Steps.Count), Token, async (steps, token) =>
        {
            using var workspace = ClientWorkspace.WithStandardBuild();
            var files = new StoppingClientFolderFiles(steps);

            var result = await workspace.InstallAsync(files: files, token: token);

            Assert.True(files.Stopped);
            Assert.Equal(result.IsReady, (await workspace.StateAsync()).IsReady);
            Assert.True((await workspace.InstallAsync(token: token)).IsReady);
            Assert.Equal(ClientWorkspace.StandardTree, workspace.ClientTree());
            Assert.False(Directory.Exists(workspace.Staging));
        });
    }

    [Fact]
    public async Task ACancelBeforeTheClientFolderChangesLeavesItAsItWasAndLaterOnesComeTooLate()
    {
        using var whole = await WithBuildOneAndOwnFilesAsync();
        var all = new StoppingClientFolderFiles();
        Assert.True((await whole.InstallAsync("build-2", all, token: Token)).IsReady);
        var firstChange = all.Steps.FindIndex(step => step == ("delete", whole.Marker)) + 1;
        Assert.True(firstChange > 5, $"The client folder changed at step {firstChange}.");

        await Parallel.ForEachAsync(Enumerable.Range(1, all.Steps.Count), Token, async (steps, token) =>
        {
            using var workspace = await WithBuildOneAndOwnFilesAsync();
            var before = workspace.Everything();
            using var source = new CancellationTokenSource();
            var files = new StoppingClientFolderFiles(onStep: step =>
            {
                if (step == steps)
                {
                    source.Cancel();
                }
            });

            var install = workspace.InstallAsync("build-2", files, token: source.Token);
            if (steps >= firstChange)
            {
                Assert.True((await install).IsReady);
            }
            else
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => install);
                Assert.Equal(before, workspace.Everything());
                Assert.True((await workspace.StateAsync()).IsReady);
                Assert.True((await workspace.InstallAsync("build-2", token: token)).IsReady);
            }

            Assert.Equal(SecondTree, workspace.ClientTree());
        });
    }

    [Fact]
    public async Task ACancelledTokenStopsBeforeAnything()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        var before = workspace.Everything();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => workspace.InstallAsync(token: new CancellationToken(canceled: true)));

        Assert.Equal(before, workspace.Everything());
    }

    [Fact]
    public async Task ProgressGrowsToItsTotal()
    {
        using var workspace = new ClientWorkspace();
        var content = new byte[3 * 1024 * 1024];
        new Random(1).NextBytes(content);
        workspace.AddBuild(
            ClientWorkspace.Build,
            ClientWorkspace.LibraryContent,
            WithLibrary().Build(),
            new ZipBuilder().Add("large.bin", content).Build());
        var progress = new RecordingProgress();

        await workspace.InstallAsync(progress: progress, token: Token);

        Assert.True(progress.Reports.Count >= 4, $"Only {progress.Reports.Count} reports.");
        Assert.Equal(progress.Reports.OrderBy(report => report.Done), progress.Reports);
        Assert.Equal(progress.Reports[^1].Total, progress.Reports[^1].Done);
        Assert.Single(progress.Reports.Select(report => report.Total).Distinct());
    }

    // Links. A folder link is a junction where Windows allows no other.
    [Theory]
    [InlineData("prefix")]
    [InlineData("drive_c")]
    [InlineData("drive_c/Program Files (x86)")]
    [InlineData("drive_c/Program Files (x86)/Steam")]
    [InlineData("drive_c/Program Files (x86)/Steam.paneport-staging")]
    [InlineData("drive_c/Program Files (x86)/Steam/bin")]
    [InlineData("drive_c/Program Files (x86)/Steam/empty")]
    [InlineData("drive_c/Program Files (x86)/Steam/steamclient64.dll")]
    [InlineData("drive_c/Program Files (x86)/Steam/paneport-client.json")]
    public async Task ALinkToAFolderOnTheWayRefusesAndNothingBehindItChanges(string link)
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        var path = link == "prefix" ? workspace.Prefix : Path.Combine(workspace.Prefix, link.Replace('/', Path.DirectorySeparatorChar));

        // What the link replaces moves behind it, so that the way goes on there.
        if (Directory.Exists(path))
        {
            Directory.Move(path, workspace.Outside);
        }
        else
        {
            Directory.CreateDirectory(workspace.Outside);
        }

        await File.WriteAllTextAsync(Path.Combine(workspace.Outside, "helper.dll"), "MZ outside", Token);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!LinkSupport.TryCreateFolderLink(path, workspace.Outside))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        var before = ClientWorkspace.TreeOf(workspace.Outside);

        Assert.Equal(ClientInstallRefusal.LinkInTheWay, (await workspace.InstallAsync(token: Token)).Refusal);

        Assert.Equal(before, ClientWorkspace.TreeOf(workspace.Outside));
        Assert.True(new DirectoryInfo(path).LinkTarget is not null);
    }

    [Theory]
    [InlineData("steam-client")]
    [InlineData("build")]
    public async Task ALinkOnTheWayToThePackagesRefuses(string which)
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        var path = which == "build" ? workspace.BuildFolder() : Path.GetDirectoryName(workspace.BuildFolder())!;
        Directory.Move(path, workspace.Outside);
        if (!LinkSupport.TryCreateFolderLink(path, workspace.Outside))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        Assert.Equal(ClientInstallRefusal.LinkInTheWay, (await workspace.InstallAsync(token: Token)).Refusal);
        Assert.False(Directory.Exists(workspace.Client));
    }

    [Theory]
    [InlineData("package-0.zip")]
    [InlineData("~unpacked-files.json")]
    [InlineData("steamclient64.dll")]
    [InlineData("resource/text.txt")]
    public async Task ALinkToAFileInAFilesPlaceRefusesAndItsTargetStays(string name)
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        var path = name is "package-0.zip" or "~unpacked-files.json" ? Path.Combine(workspace.BuildFolder(), name) : workspace.InClient(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path))
        {
            File.Move(path, workspace.Outside);
        }
        else
        {
            await File.WriteAllTextAsync(workspace.Outside, "outside", Token);
        }

        if (!LinkSupport.TryCreateFileLink(path, workspace.Outside))
        {
            Assert.Skip("This system does not let the test create a link to a file.");
        }

        var before = await File.ReadAllBytesAsync(workspace.Outside, Token);

        Assert.Equal(ClientInstallRefusal.LinkInTheWay, (await workspace.InstallAsync(token: Token)).Refusal);

        Assert.Equal(before, await File.ReadAllBytesAsync(workspace.Outside, Token));
    }

    [Fact]
    public async Task ALinkInALeftStagingFolderIsNotFollowedWhenTheFolderIsCleared()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        Directory.CreateDirectory(workspace.Staging);
        Directory.CreateDirectory(workspace.Outside);
        await File.WriteAllTextAsync(Path.Combine(workspace.Outside, "kept.txt"), "kept", Token);
        if (!LinkSupport.TryCreateFolderLink(Path.Combine(workspace.Staging, "link"), workspace.Outside))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        Assert.True((await workspace.InstallAsync(token: Token)).IsReady);

        Assert.Equal(["kept.txt=kept"], ClientWorkspace.TreeOf(workspace.Outside));
        Assert.False(Directory.Exists(workspace.Staging));
    }

    [Fact]
    public async Task TheLogNeverHoldsAPathOrAFileName()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        await workspace.InstallAsync(token: Token);
        workspace.WriteInClient("bin/helper.dll", "MZ changed");
        workspace.WriteInClient("strange.dll", "MZ strange");
        await workspace.CheckAsync(token: Token);
        File.Delete(workspace.Marker);
        await workspace.InstallAsync(files: new StoppingClientFolderFiles(5), token: Token);

        Assert.NotEmpty(workspace.Log.Lines);
        foreach (var line in workspace.Log.Lines)
        {
            Assert.StartsWith($"Build {ClientWorkspace.Build}: ", line.Message, StringComparison.Ordinal);
            foreach (var secret in new[] { workspace.Container, "helper", "strange", "drive_c", "Steam/", ".dll" })
            {
                Assert.DoesNotContain(secret, line.Message, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void EveryRefusalHasItsOwnReason()
    {
        var texts = Enum.GetValues<ClientInstallRefusal>().Select(ClientInstallTexts.Describe).ToList();

        Assert.Equal(texts.Count, texts.Distinct(StringComparer.Ordinal).Count());
    }

    // The check value of the CRC-32 of the zip format, for the nine digits from 1.
    [Fact]
    public void TheChecksumIsTheOneOfTheZipFormat()
    {
        var checksum = new Crc32();
        checksum.Append("1234"u8);
        checksum.Append("56789"u8);

        Assert.Equal(0xCBF43926, checksum.Value);
    }

    private static void AddSecondBuild(ClientWorkspace workspace) => workspace.AddBuild(
        "build-2",
        "MZ library of build 2",
        new ZipBuilder().Add(ClientWorkspace.Library, "MZ library of build 2").Add("bin/new.dll", "MZ new").Add("resource/text.txt", "text 2").Build());

    // A client folder that is in use: the first build, and files that the client wrote.
    private static async Task<ClientWorkspace> WithBuildOneAndOwnFilesAsync()
    {
        var workspace = ClientWorkspace.WithStandardBuild();
        AddSecondBuild(workspace);
        Assert.True((await workspace.InstallAsync(token: Token)).IsReady);
        workspace.WriteOwnFiles();
        return workspace;
    }

    private static IReadOnlyList<string> SecondTree { get; } =
    [
        .. ClientWorkspace.Sorted(
        [
            "bin/new.dll=MZ new", "resource/text.txt=text 2", $"{ClientWorkspace.Library}=MZ library of build 2", .. ClientWorkspace.OwnFiles,
        ]),
    ];

    private sealed class RecordingProgress : IProgress<ClientInstallProgress>
    {
        public List<ClientInstallProgress> Reports { get; } = [];

        public void Report(ClientInstallProgress value) => Reports.Add(value);
    }
}
