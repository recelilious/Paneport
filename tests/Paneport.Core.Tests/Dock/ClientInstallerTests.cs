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
        Assert.Equal(["resource/text.txt"], list.Files.Where(file => !file.IsProgram).Select(file => file.Path));
    }

    [Fact]
    public async Task TheResultGivesTheHashesTheLibrarysPackageAndEveryPathInTheClientFolder()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        var pins = workspace.Table().FindBuild(ClientWorkspace.Build)!.Unpacked;
        var first = await workspace.InstallAsync(token: Token);

        foreach (var observed in new[] { first.Observed, (await workspace.InstallAsync(token: Token)).Observed, (await workspace.StateAsync()).Observed })
        {
            Assert.NotNull(observed);
            Assert.Equal(pins, observed.Unpacked);
            Assert.Equal("package-0.zip", observed.LibraryPackage);
            Assert.Equal(ClientWorkspace.TreeOf(workspace.Client).Select(line => line.Split('=')[0]), observed.Paths);
            Assert.Contains("paneport-client.json", observed.Paths);
        }

        Assert.Equal(pins!.ListSha256, ClientPinMaker.ListHashOf(await File.ReadAllBytesAsync(workspace.ListOf(), Token)));
        File.Delete(workspace.Marker);
        Assert.Null((await workspace.StateAsync()).Observed);
    }

    [Fact]
    public async Task AListThatDoesNotMatchItsPinRefusesTheBuildBeforeAnythingChanges()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        workspace.WriteOwnFiles();
        var before = workspace.Everything();
        var right = workspace.Table().FindBuild(ClientWorkspace.Build)!.Unpacked!.ListSha256;
        workspace.ChangePins = pins => pins.Replace(right, new string('0', 64), StringComparison.Ordinal);

        Assert.Equal(ClientInstallRefusal.ListMismatch, (await workspace.InstallAsync(token: Token)).Refusal);
        Assert.Equal(before, workspace.Everything());
    }

    [Fact]
    public async Task AListAboveItsOwnLimitRefusesTheBuildBeforeAnythingChanges()
    {
        using var workspace = new ClientWorkspace();
        var part = new string('中', 60);
        var zip = WithLibrary();
        for (var i = 0; i < 19_000; i++)
        {
            zip.Add($"{part}/{part}/{part}/{part}/{part}/{i}", []);
        }

        workspace.AddBuild(ClientWorkspace.Build, ClientWorkspace.LibraryContent, zip.Build());
        var files = new StoppingClientFolderFiles { Discard = workspace.Staging };

        Assert.Equal(ClientInstallRefusal.TooLarge, (await workspace.InstallAsync(files: files, token: Token)).Refusal);
        Assert.False(Directory.Exists(workspace.Client));
        Assert.False(File.Exists(workspace.ListOf()));
    }

    // Two runs at a time would share the staging folder. The wait only bounds how long a second run that
    // wrongly starts may take to show itself; the test never fails because of it.
    [Fact]
    public async Task OnlyOneCallRunsAtATime()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        using var inside = new SemaphoreSlim(0);
        using var leave = new ManualResetEventSlim();
        using var installer = workspace.Installer(new StoppingClientFolderFiles(onStep: _ =>
        {
            inside.Release();
            leave.Wait(Token);
        }));

        var first = installer.InstallAsync(ClientWorkspace.Build, workspace.Prefix, null, Token);
        await inside.WaitAsync(Token);
        var second = installer.GetStateAsync(ClientWorkspace.Build, workspace.Prefix, Token);
        var early = await Task.WhenAny(second, Task.Delay(TimeSpan.FromMilliseconds(300), Token)) == second;
        leave.Set();

        Assert.False(early);
        Assert.True((await first).IsReady);
        Assert.True((await second).IsReady);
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
    [InlineData("""{ "schema": 1, "version": 1, "wineRevision": "\ud800", "replaceOnUpdate": [] }""")]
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

    // The way to the client folder.
    [Theory]
    [InlineData("drive_c", "Program Files (x86)?", nameof(ClientFolderKind.Folder), ClientInstallRefusal.LinkInTheWay)]
    [InlineData("drive_c", "PROGRAM FILES (X86)?", nameof(ClientFolderKind.File), ClientInstallRefusal.LinkInTheWay)]
    [InlineData("drive_c", "PROGRAM FILES (X86)", nameof(ClientFolderKind.Folder), ClientInstallRefusal.AmbiguousFolder)]
    [InlineData("drive_c/Program Files (x86)", "Steam?", nameof(ClientFolderKind.File), ClientInstallRefusal.LinkInTheWay)]
    [InlineData("drive_c/Program Files (x86)", "sTEAM", nameof(ClientFolderKind.Folder), ClientInstallRefusal.AmbiguousFolder)]
    [InlineData("drive_c/Program Files (x86)", "sTEAM", nameof(ClientFolderKind.File), ClientInstallRefusal.AmbiguousFolder)]
    [InlineData("", "DRIVE_C", nameof(ClientFolderKind.Folder), ClientInstallRefusal.AmbiguousFolder)]
    public async Task AnotherEntryThatWineCouldFindOnTheWayRefusesEveryCall(string folder, string name, string kind, ClientInstallRefusal refusal)
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        Assert.True((await workspace.InstallAsync(token: Token)).IsReady);
        var path = folder.Length == 0 ? workspace.Prefix : Path.Combine(workspace.Prefix, folder.Replace('/', Path.DirectorySeparatorChar));
        var before = workspace.Everything();
        var files = new ExtraClientFolderFiles(path, (name, Enum.Parse<ClientFolderKind>(kind), null));
        using var installer = workspace.Installer(files);

        Assert.Equal(refusal, (await installer.GetStateAsync(ClientWorkspace.Build, workspace.Prefix, Token)).Refusal);
        Assert.Equal(refusal, (await installer.InstallAsync(ClientWorkspace.Build, workspace.Prefix, null, Token)).Refusal);
        Assert.Equal(refusal, (await installer.CheckAsync(ClientWorkspace.Build, workspace.Prefix, Token)).Refusal);
        Assert.Empty(files.Deleted);
        Assert.Equal(before, workspace.Everything());
    }

    // Drive C:, which a session makes when the prefix has none.
    [Theory]
    [InlineData(nameof(ClientFolderKind.Link), "../drive_c", null)]
    [InlineData(nameof(ClientFolderKind.Link), "../other", ClientInstallRefusal.DriveElsewhere)]
    [InlineData(nameof(ClientFolderKind.Link), "/", ClientInstallRefusal.DriveElsewhere)]
    [InlineData(nameof(ClientFolderKind.Link), null, ClientInstallRefusal.DriveElsewhere)]
    [InlineData(nameof(ClientFolderKind.Folder), null, ClientInstallRefusal.DriveElsewhere)]
    [InlineData(nameof(ClientFolderKind.File), null, ClientInstallRefusal.DriveElsewhere)]
    public async Task ADriveThatIsNotThePrefixsOwnFolderRefuses(string kind, string? leadsTo, ClientInstallRefusal? refusal)
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        var drives = Path.Combine(workspace.Prefix, "dosdevices");
        Directory.CreateDirectory(drives);
        Assert.True((await workspace.InstallAsync(token: Token)).IsReady);
        var files = new ExtraClientFolderFiles(drives, ("d:", ClientFolderKind.Link, "/elsewhere"), ("c:", Enum.Parse<ClientFolderKind>(kind), leadsTo));

        Assert.Equal(refusal, (await workspace.CheckAsync(files: files, token: Token)).Refusal);
        Assert.Equal(refusal, (await workspace.InstallAsync(files: files, token: Token)).Refusal);
    }

    [Fact]
    public async Task AFileInThePlaceOfTheDrivesFolderRefuses()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        await File.WriteAllTextAsync(Path.Combine(workspace.Prefix, "dosdevices"), "own", Token);

        Assert.Equal(ClientInstallRefusal.DriveElsewhere, (await workspace.InstallAsync(token: Token)).Refusal);
    }

    // The same with a link of the file system, where one can have this name.
    [Theory]
    [InlineData("../drive_c", null)]
    [InlineData("../other", ClientInstallRefusal.DriveElsewhere)]
    public async Task ARealLinkOfDriveCIsReadWithoutFollowingIt(string leadsTo, ClientInstallRefusal? refusal)
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        var drives = Path.Combine(workspace.Prefix, "dosdevices");
        Directory.CreateDirectory(drives);
        if (OperatingSystem.IsWindows())
        {
            // Windows allows no entry with the name of a drive, so there is nothing to read here.
            Assert.ThrowsAny<IOException>(() => Directory.CreateDirectory(drives + "/c:"));
            return;
        }

        Directory.CreateSymbolicLink(Path.Combine(drives, "c:"), leadsTo);

        Assert.Equal(refusal, (await workspace.InstallAsync(token: Token)).Refusal);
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

    [Fact]
    public async Task ARefusalNamesThePackageThatIsNoZip()
    {
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(
            ClientWorkspace.Build, ClientWorkspace.LibraryContent, WithLibrary().Build(), Encoding.UTF8.GetBytes("This is no zip file at all, whatever its pin says."));

        Assert.Equal(["- no zip file that can be read: package-1.zip"], (await workspace.InstallAsync(token: Token)).Details);
    }

    // LZMA is the way of the packages that Paneport does not ask for, so it may be met inside a zip too.
    [Theory]
    [InlineData(0, true)]
    [InlineData(12, false)]
    [InlineData(14, false)]
    public async Task AnEntryThatIsPackedInAnUnknownWayRefusesThePackageBeforeAnythingIsWritten(ushort method, bool allowed)
    {
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(
            ClientWorkspace.Build,
            ClientWorkspace.LibraryContent,
            WithLibrary().Build(),
            new ZipBuilder().Add("bin/a.dll", Encoding.UTF8.GetBytes("MZ a"), level: System.IO.Compression.CompressionLevel.NoCompression).BuildWithStatedMethod(method));
        var files = new StoppingClientFolderFiles();

        var result = await workspace.InstallAsync(files: files, token: Token);

        Assert.Equal(allowed ? null : ClientInstallRefusal.EntryUnreadable, result.Refusal);
        Assert.Equal(allowed ? [] : ["- encrypted, or packed in a way that cannot be read, in package-1.zip: bin/a.dll"], result.Details.Skip(1));
        Assert.Equal(allowed, files.Steps.Any(step => step.Operation == "create"));
    }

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
    [InlineData("..\\up.dll")]
    [InlineData("bin\\..\\..\\up.dll")]
    [InlineData("bin/..\\up.dll")]
    [InlineData("\\absolute.dll")]
    [InlineData("\\\\start.dll")]
    [InlineData("bin\\\\twice.dll")]
    [InlineData("bin/\\twice.dll")]
    [InlineData("C:\\drive.dll")]
    [InlineData("bin\\con.dll")]
    [InlineData("folder.\\file.dll")]
    [InlineData("\\")]
    [InlineData("..\\")]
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
        AssertRefusedAsync(ClientInstallRefusal.UnsafeName, WithLibrary().Add(name, name.EndsWith('/') || name.EndsWith('\\') ? string.Empty : "x").Build());

    // The first round on an iPhone ended here on 2026-12-31: a package of Valve's held a name that the
    // rules refused then. A backslash between names is what zip writers on Windows leave.
    [Fact]
    public async Task ABackslashSeparatesNamesAsASlashDoes()
    {
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(
            ClientWorkspace.Build,
            ClientWorkspace.LibraryContent,
            WithLibrary().Add("bin\\", string.Empty).Add("bin\\helper.dll", "MZ helper").Add("bin/cef\\locales/en.pak", "en").Add("empty\\", string.Empty).Build(),
            new ZipBuilder().Add("bin\\steam.exe", "MZ steam").Add("userdata\\1\\save.dat", "package").Add("bin/other.dll", "MZ other").Build());

        var result = await workspace.InstallAsync(token: Token);

        Assert.True(result.IsReady, result.Reason);
        Assert.Equal(
            ["bin/cef/locales/en.pak=en", "bin/helper.dll=MZ helper", "bin/other.dll=MZ other", $"{ClientWorkspace.Library}={ClientWorkspace.LibraryContent}"],
            workspace.ClientTree());
        Assert.True(Directory.Exists(workspace.InClient("empty")));
        Assert.Equal((4, 2), (result.Files, result.LeftOut));
        Assert.Equal(["Entries of the packages: 8; with a backslash in the name 6, in another spelling 0, the same file again 0"], result.Details);

        // The check finds a program in its package again, however the package writes the name.
        workspace.WriteInClient("bin/helper.dll", "MZ changed");
        var check = await workspace.CheckAsync(token: Token);
        Assert.Equal((true, 1), (check.MayStart, check.Repaired));
        Assert.Contains("bin/helper.dll=MZ helper", workspace.ClientTree());
    }

    // Windows takes both spellings for one folder, and the iPhone's file system does not.
    [Fact]
    public async Task AFolderInTwoSpellingsIsOneFolderInTheFirst()
    {
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(
            ClientWorkspace.Build,
            ClientWorkspace.LibraryContent,
            WithLibrary().Add("Bin/", string.Empty).Add("Bin/a.dll", "MZ a").Build(),
            new ZipBuilder().Add("BIN/", string.Empty).Add("bin/Cef/b.dll", "MZ b").Add("bin/cef/c.dll", "MZ c").Build());

        var result = await workspace.InstallAsync(token: Token);

        Assert.True(result.IsReady, result.Reason);
        Assert.Equal(
            ["Bin/Cef/b.dll=MZ b", "Bin/Cef/c.dll=MZ c", "Bin/a.dll=MZ a", $"{ClientWorkspace.Library}={ClientWorkspace.LibraryContent}"],
            workspace.ClientTree());
        Assert.Contains("in another spelling 3,", Assert.Single(result.Details), StringComparison.Ordinal);

        File.Delete(workspace.InClient("Bin/Cef/c.dll"));
        Assert.Equal(1, (await workspace.CheckAsync(token: Token)).Repaired);
        Assert.Contains("Bin/Cef/c.dll=MZ c", workspace.ClientTree());
    }

    [Theory]
    [InlineData("bin/a.dll")]
    [InlineData("bin\\a.dll")]
    [InlineData("BIN/A.dll")]
    public async Task AFileThatComesAgainWithTheSameContentIsOneFile(string again)
    {
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(
            ClientWorkspace.Build,
            ClientWorkspace.LibraryContent,
            WithLibrary().Add("bin/a.dll", "MZ a").Add(again, "MZ a").Build(),
            new ZipBuilder().Add(again, "MZ a").Build());

        var result = await workspace.InstallAsync(token: Token);

        Assert.True(result.IsReady, result.Reason);
        Assert.Equal(["bin/a.dll=MZ a", $"{ClientWorkspace.Library}={ClientWorkspace.LibraryContent}"], workspace.ClientTree());
        Assert.EndsWith("the same file again 2", Assert.Single(result.Details), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a.dll", "a.dll")]
    [InlineData("a.dll", "A.DLL")]
    [InlineData("bin/a.dll", "bin/A.dll")]
    [InlineData("bin/a.dll", "bin\\a.dll")]
    [InlineData("a", "a/b.dll")]
    [InlineData("a/b.dll", "a")]
    [InlineData("a", "a/")]
    [InlineData("a/", "a")]
    public async Task TwoEntriesThatClashRefuseThePackageAndTheBuild(string first, string second)
    {
        static string contentOf(string name, string content) => name.EndsWith('/') ? string.Empty : content;

        await AssertRefusedAsync(
            ClientInstallRefusal.NameClash, WithLibrary().Add(first, contentOf(first, "x")).Add(second, contentOf(second, "y")).Build());

        // The same across two packages.
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(
            ClientWorkspace.Build,
            ClientWorkspace.LibraryContent,
            WithLibrary().Add(first, contentOf(first, "x")).Build(),
            new ZipBuilder().Add(second, contentOf(second, "y")).Build());

        var result = await workspace.InstallAsync(token: Token);

        Assert.Equal(ClientInstallRefusal.NameClash, result.Refusal);
        Assert.Equal($"- another file or folder has this name, in package-1.zip: {second}", result.Details[^1]);
    }

    // Each round on an iPhone costs somebody a quarter of an hour, so a build that is refused says at
    // once everything that is in the way.
    [Fact]
    public async Task ARefusedBuildNamesEveryEntryThatIsInTheWayAndWritesNothing()
    {
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(
            ClientWorkspace.Build,
            ClientWorkspace.LibraryContent,
            WithLibrary().Add("bin\\a.dll", "MZ a").Add("..\\up.dll", "x").Add("link", "target", UnixLink << 16).Build(),
            new ZipBuilder().Add("bin/A.dll", "MZ other").Add("line\nbreak\u2028", "x").Add(new string('n', 300), "x").Build());
        var files = new StoppingClientFolderFiles();

        var result = await workspace.InstallAsync(files: files, token: Token);

        Assert.Equal(ClientInstallRefusal.UnsafeName, result.Refusal);
        Assert.Equal(
            [
                "Entries of the packages: 7; with a backslash in the name 2, in another spelling 0, the same file again 0",
                "- a name that is not allowed, in package-0.zip: ..\\up.dll",
                "- a link or another special file, in package-0.zip: link",
                "- another file or folder has this name, in package-1.zip: bin/A.dll",
                "- a name that is not allowed, in package-1.zip: line?break?",
                $"- a name that is not allowed, in package-1.zip: {new string('n', 200)}...",
            ],
            result.Details);
        Assert.DoesNotContain(files.Steps, step => step.Operation == "create");

        // The names are for the record of a try. The app's log gets none.
        Assert.All(workspace.Log.Lines, line => Assert.DoesNotContain("up.dll", line.Message, StringComparison.Ordinal));
        Assert.Contains(workspace.Log.Lines, line => line.Message.EndsWith("Not ready: A package holds a file name that is not allowed.", StringComparison.Ordinal));
    }

    // A phone without space ends the unpacking after all packages were read, and what was seen of them stays.
    [Fact]
    public async Task AStorageThatFailsKeepsWhatWasSeenOfThePackages()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        var files = new StoppingClientFolderFiles(4);

        var result = await workspace.InstallAsync(files: files, token: Token);

        Assert.True(files.Stopped);
        Assert.Equal(ClientInstallRefusal.StorageFailed, result.Refusal);
        Assert.Equal(["Entries of the packages: 6; with a backslash in the name 0, in another spelling 0, the same file again 0"], result.Details);
        Assert.Contains(workspace.Log.Lines, line => line.Message.EndsWith("Reading or writing a file failed with IOException.", StringComparison.Ordinal));
        Assert.DoesNotContain(workspace.Log.Lines, line => line.Message.Contains("Not ready", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ManyEntriesThatAreInTheWayAreCounted()
    {
        using var workspace = new ClientWorkspace();
        var package = WithLibrary();
        for (var i = 0; i < 25; i++)
        {
            package.Add($"what{i}?", "x");
        }

        workspace.AddBuild(ClientWorkspace.Build, ClientWorkspace.LibraryContent, package.Build());

        var details = (await workspace.InstallAsync(token: Token)).Details;

        Assert.Equal(22, details.Count);
        Assert.Equal(["- a name that is not allowed, in package-0.zip: what19?", "- and 5 more"], details.TakeLast(2));
    }

    // A zip writer can leave the separator at the end of a folder's name away.
    [Fact]
    public async Task AFolderMayBeSaidByItsAttributeAlone()
    {
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(
            ClientWorkspace.Build, ClientWorkspace.LibraryContent, WithLibrary().Add("bin", string.Empty, 0x10).Add("bin/a.dll", "MZ a").Build());

        var result = await workspace.InstallAsync(token: Token);

        Assert.True(result.IsReady, result.Reason);
        Assert.Contains("bin/a.dll=MZ a", workspace.ClientTree());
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

        var result = await workspace.InstallAsync(token: Token);

        Assert.Equal(ClientInstallRefusal.DamagedEntry, result.Refusal);
        Assert.Equal(
            ["Entries of the packages: 2; with a backslash in the name 0, in another spelling 0, the same file again 0", "- damaged, in package-1.zip: a.dll"],
            result.Details);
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
        var names = new ClientPackageNames();
        using var one = OpenAlone(workspace, new ZipBuilder().Add("one", "a").BuildWithStatedSize(Stated));
        using var two = OpenAlone(workspace, new ZipBuilder().Add("two", "a").BuildWithStatedSize(Stated));
        var plan = one.ReadPlan(claims, names, 0, 0);
        Assert.Empty(plan.Problems);
        var problem = Assert.Single(two.ReadPlan(claims, names, plan.EntryCount, plan.BytesSoFar).Problems);
        Assert.Equal((ClientInstallRefusal.TooLarge, "package-0.zip", "two"), (problem.Refusal, problem.Package, problem.Entry));
        Assert.Equal(2, names.Entries);
    }

    // Zip files as other programs write them.
    [Theory]
    [InlineData("descriptors")]
    [InlineData("zip64")]
    public async Task OtherFormsOfAZipFileAreRead(string form)
    {
        using var workspace = new ClientWorkspace();
        var zip = WithLibrary().Add("bin/", string.Empty).Add("bin/a.dll", new string('a', 3000));
        workspace.AddBuild(
            ClientWorkspace.Build, ClientWorkspace.LibraryContent, form == "zip64" ? zip.BuildZip64() : zip.BuildWithDataDescriptors());

        var result = await workspace.InstallAsync(token: Token);

        Assert.True(result.IsReady, result.Reason);
        Assert.Equal(["bin/a.dll=" + new string('a', 3000), $"{ClientWorkspace.Library}={ClientWorkspace.LibraryContent}"], workspace.ClientTree());
    }

    [Fact]
    public Task AnEncryptedEntryRefusesThePackage() =>
        AssertRefusedAsync(ClientInstallRefusal.EntryUnreadable, WithLibrary().BuildEncrypted());

    [Theory]
    [InlineData(ClientInstaller.MaxDepth, null)]
    [InlineData(ClientInstaller.MaxDepth + 1, ClientInstallRefusal.TooLarge)]
    public async Task TheDepthOfAPathIsLimited(int names, ClientInstallRefusal? refusal)
    {
        foreach (var end in new[] { "a", "a/" })
        {
            using var workspace = new ClientWorkspace();
            var path = string.Concat(Enumerable.Repeat("a/", names - 1)) + end;
            workspace.AddBuild(
                ClientWorkspace.Build, ClientWorkspace.LibraryContent, WithLibrary().Add(path, end == "a" ? "x" : string.Empty).Build());

            Assert.Equal(refusal, (await workspace.InstallAsync(token: Token)).Refusal);
        }
    }

    // Changed bytes anywhere in a zip file give a refusal, never an exception or a build that is not
    // the pinned one. The pins of the package itself match, so that the zip reader gets to see it.
    [Fact]
    public async Task ADamagedZipFileGivesARefusalAndNoException()
    {
        var zip = WithLibrary().Add("bin/", string.Empty).Add("bin/a.dll", new string('a', 300)).Build();
        var random = new Random(7);
        var damaged = Enumerable.Range(0, zip.Length).Select(i =>
        {
            var copy = (byte[])zip.Clone();
            copy[i] ^= (byte)random.Next(1, 256);
            return i % 7 == 0 ? copy[..random.Next(1, copy.Length)] : copy;
        }).ToList();

        await Parallel.ForEachAsync(damaged, Token, async (bytes, token) =>
        {
            using var workspace = new ClientWorkspace();
            workspace.AddCandidate(ClientWorkspace.Build, bytes);

            var result = await workspace.InstallAsync(token: token);

            Assert.True(result.IsReady || !Directory.Exists(workspace.Client), result.Reason);
        });
    }

    [Theory]
    [InlineData(ClientInstaller.MaxEntries * 3, null)]
    [InlineData(ClientInstaller.MaxEntries * 3, 5)]
    [InlineData(5, ClientInstaller.MaxEntries * 3)]
    public void TooManyEntriesAreRefusedBeforeTheZipReaderListsThem(int count, int? stated)
    {
        using var workspace = new ClientWorkspace();

        var refused = Assert.Throws<ClientInstallRefusedException>(() => OpenAlone(workspace, ZipBuilder.ManyHeaders(count, stated)));

        Assert.Equal(ClientInstallRefusal.TooLarge, refused.Refusal);
    }

    [Fact]
    public async Task TheNumberOfEntriesCountsOverAllPackages()
    {
        static byte[] foldersOnly(string prefix, int count)
        {
            var zip = new ZipBuilder();
            for (var i = 0; i < count; i++)
            {
                zip.Add($"{prefix}{i}/", []);
            }

            return zip.Build();
        }

        // Neither build holds a library, which is looked for after every package has been counted.
        using var workspace = new ClientWorkspace();
        var many = foldersOnly("a", ClientInstaller.MaxEntries - 10);
        workspace.AddBuild(ClientWorkspace.Build, ClientWorkspace.LibraryContent, many, foldersOnly("b", 11));
        workspace.AddBuild("build-2", ClientWorkspace.LibraryContent, many, foldersOnly("b", 10));
        var files = new StoppingClientFolderFiles { Discard = workspace.Staging };

        Assert.Equal(ClientInstallRefusal.TooLarge, (await workspace.InstallAsync(files: files, token: Token)).Refusal);
        Assert.Equal(ClientInstallRefusal.LibraryMissing, (await workspace.InstallAsync("build-2", files, token: Token)).Refusal);
    }

    private static ClientPackageReader OpenAlone(ClientWorkspace workspace, byte[] zip)
    {
        var id = "alone-" + Guid.NewGuid().ToString("N");
        workspace.AddBuild(id, "x", zip);
        var table = workspace.Table();
        var pin = table.FindBuild(id)!.Packages[0];
        return ClientPackageReader.Open(
            new PhysicalClientFolderFiles(), new ClientPackageVerifier(table), id, pin, Path.Combine(workspace.BuildFolder(id), pin.File), ClientInstaller.MaxEntries, null, Token);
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

        var refused = Record.Exception(() =>
        {
            using var package = OpenAlone(workspace, zip.Build());
            package.ReadPlan(new ClientPathClaims(), new ClientPackageNames(), 0, 0);
        }) as ClientInstallRefusedException;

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
    [InlineData("resource/text.txt/deep/x")]
    public async Task SomethingElseInTheWayIsRemovedAndNothingBesidesIt(string own)
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        workspace.WriteOwnFiles();
        workspace.WriteInClient(own, "own");

        Assert.True((await workspace.InstallAsync(token: Token)).IsReady);

        Assert.True((await workspace.CheckAsync(token: Token)).MayStart);
        Assert.Equal(ClientWorkspace.Sorted([.. ClientWorkspace.StandardTree, .. ClientWorkspace.OwnFiles]), workspace.ClientTree());
        Assert.True(Directory.Exists(workspace.InClient("empty")));
    }

    [Fact]
    public async Task AReadOnlyFileInAFilesPlaceIsReplaced()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        workspace.WriteInClient(ClientWorkspace.Library, "MZ own");
        File.SetAttributes(workspace.InClient(ClientWorkspace.Library), FileAttributes.ReadOnly);

        Assert.True((await workspace.InstallAsync(token: Token)).IsReady);

        Assert.Equal(ClientWorkspace.StandardTree, workspace.ClientTree());
    }

    // The list lies beside the packages, where nothing of the client's belongs.
    [Fact]
    public async Task AFolderInThePlaceOfTheListRefusesAndChangesNothing()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        workspace.WriteOwnFiles();
        Directory.CreateDirectory(workspace.ListOf());
        var before = workspace.Everything();

        Assert.Equal(ClientInstallRefusal.PlaceTaken, (await workspace.InstallAsync(token: Token)).Refusal);
        Assert.Equal(before, workspace.Everything());
    }

    [Fact]
    public async Task AFolderOfTheOldBuildMayBecomeAFileAndAFileAFolder()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        workspace.AddBuild(
            "build-2",
            ClientWorkspace.LibraryContent,
            WithLibrary().Add("bin", "a file now").Add("only-in-1.dll/deep/a.txt", "a folder now").Build());
        Assert.True((await workspace.InstallAsync(token: Token)).IsReady);
        workspace.WriteOwnFiles();

        Assert.True((await workspace.InstallAsync("build-2", token: Token)).IsReady);

        Assert.Equal(
            ClientWorkspace.Sorted(
            [
                "bin=a file now", "only-in-1.dll/deep/a.txt=a folder now", $"{ClientWorkspace.Library}={ClientWorkspace.LibraryContent}", .. ClientWorkspace.OwnFiles,
            ]),
            workspace.ClientTree());
        Assert.False(Directory.Exists(workspace.InClient("resource")));

        Assert.True((await workspace.InstallAsync(token: Token)).IsReady);

        Assert.Equal(ClientWorkspace.Sorted([.. ClientWorkspace.StandardTree, .. ClientWorkspace.OwnFiles]), workspace.ClientTree());
    }

    [Fact]
    public async Task AFolderOfTheOldBuildThatHoldsAnotherFileStays()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        AddSecondBuild(workspace);
        workspace.AddBuild("build-3", ClientWorkspace.LibraryContent, WithLibrary().Build());
        await workspace.InstallAsync(token: Token);
        workspace.WriteInClient("resource/own.txt", "own");

        Assert.True((await workspace.InstallAsync("build-3", token: Token)).IsReady);

        Assert.Equal(["resource/own.txt=own", $"{ClientWorkspace.Library}={ClientWorkspace.LibraryContent}"], workspace.ClientTree());
        Assert.False(Directory.Exists(workspace.InClient("bin")));
    }

    // A new version of the app pins another build, and the old one's list has no pin any more.
    [Fact]
    public async Task TheFilesOfABuildThatIsNoLongerPinnedGoToo()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        await workspace.InstallAsync(token: Token);
        workspace.WriteOwnFiles();
        workspace.Unpin(ClientWorkspace.Build);
        AddSecondBuild(workspace);

        Assert.True((await workspace.InstallAsync("build-2", token: Token)).IsReady);

        Assert.Equal(SecondTree, workspace.ClientTree());
    }

    // The list of a pinned build that does not match its pin names nothing to delete.
    [Fact]
    public async Task AChangedListOfAPinnedBuildDeletesNothing()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        AddSecondBuild(workspace);
        await workspace.InstallAsync(token: Token);
        workspace.WriteOwnFiles();
        var list = ClientFileList.TryParse(await File.ReadAllBytesAsync(workspace.ListOf(), Token))!;
        await File.WriteAllBytesAsync(
            workspace.ListOf(),
            new ClientFileList(list.BuildId, list.Packages, [new ClientFile("written.log", 3, new string('0', 64), false, "package-0.zip")]).Write(),
            Token);

        Assert.True((await workspace.InstallAsync("build-2", token: Token)).IsReady);

        Assert.Contains("written.log=log", workspace.ClientTree());
    }

    // A build that stopped at any point leaves no file that another build would not find.
    [Fact]
    public async Task AfterAStopAnotherBuildLeavesNothingOfTheFirst()
    {
        using var whole = ClientWorkspace.WithStandardBuild();
        var all = new StoppingClientFolderFiles();
        Assert.True((await whole.InstallAsync(files: all, token: Token)).IsReady);

        await Parallel.ForEachAsync(Enumerable.Range(0, all.Steps.Count), Token, async (steps, token) =>
        {
            using var workspace = ClientWorkspace.WithStandardBuild();
            workspace.AddBuild("build-2", ClientWorkspace.LibraryContent, WithLibrary().Build());
            await workspace.InstallAsync(files: new StoppingClientFolderFiles(steps), token: token);

            Assert.True((await workspace.InstallAsync("build-2", token: token)).IsReady);

            Assert.Equal([$"{ClientWorkspace.Library}={ClientWorkspace.LibraryContent}"], workspace.ClientTree());
        });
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
    public async Task TheListComesFirstThenTheMarkerAndTheOldFilesGoAndTheMarkerComesLast()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        AddSecondBuild(workspace);
        await workspace.InstallAsync(token: Token);
        var files = new StoppingClientFolderFiles();

        await workspace.InstallAsync("build-2", files, token: Token);

        var steps = files.Steps
            .Where(step => !step.Path.StartsWith(workspace.Staging, StringComparison.Ordinal) && step.Operation is "move" or "delete" or "empty")
            .Select(step => $"{step.Operation} {Path.GetFileName(step.Path)}")
            .ToList();
        Assert.Equal(["move ~unpacked-files.txt", "delete paneport-client.json"], steps[..2]);
        Assert.Equal(
            ["delete helper.dll", "delete only-in-1.dll", "delete steamclient64.dll", "delete text.txt", "empty bin", "empty resource"],
            ClientWorkspace.Sorted(steps[2..8]));
        Assert.Equal(["move new.dll", "move steamclient64.dll", "move text.txt"], ClientWorkspace.Sorted(steps[8..11]));
        Assert.Equal(["move paneport-client.json"], steps[11..]);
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

        // Six deletions, two folders, three moves, and the writing and moving of the marker.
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
        var firstChange = all.Steps.FindIndex(step => step.Path.StartsWith(whole.ListOf("build-2"), StringComparison.Ordinal)) + 1;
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
    [InlineData("dosdevices")]
    [InlineData("drive_c/Program Files (x86)/Steam/bin", false)]
    [InlineData("drive_c/Program Files (x86)/Steam/empty", false)]
    [InlineData("drive_c/Program Files (x86)/Steam/steamclient64.dll", false)]
    [InlineData("drive_c/Program Files (x86)/Steam/paneport-client.json", false)]
    [InlineData("drive_c/Program Files (x86)/Steam/of/no/build", false)]
    public async Task ALinkOnTheWayRefusesAndOneInTheClientFolderIsRemovedAndNothingBehindEitherChanges(string link, bool onTheWay = true)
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

        Assert.Equal(onTheWay ? ClientInstallRefusal.LinkInTheWay : null, (await workspace.InstallAsync(token: Token)).Refusal);

        Assert.Equal(before, ClientWorkspace.TreeOf(workspace.Outside));
        Assert.Equal(onTheWay, new DirectoryInfo(path).LinkTarget is not null);
        if (!onTheWay)
        {
            Assert.Equal(ClientWorkspace.StandardTree, workspace.ClientTree());
            Assert.True((await workspace.CheckAsync(token: Token)).MayStart);
        }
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
    [InlineData("package-0.zip", true)]
    [InlineData("~unpacked-files.txt", true)]
    [InlineData("steamclient64.dll", false)]
    [InlineData("resource/text.txt", false)]
    public async Task ALinkToAFileRefusesBesideThePackagesAndIsRemovedInTheClientFolderAndItsTargetStays(string name, bool refuses)
    {
        using var workspace = ClientWorkspace.WithStandardBuild();
        var path = refuses ? Path.Combine(workspace.BuildFolder(), name) : workspace.InClient(name);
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

        Assert.Equal(refuses ? ClientInstallRefusal.LinkInTheWay : null, (await workspace.InstallAsync(token: Token)).Refusal);

        Assert.Equal(refuses, new FileInfo(path).LinkTarget is not null);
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
