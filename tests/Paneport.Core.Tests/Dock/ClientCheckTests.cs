// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using Paneport.Core.Dock;
using Paneport.Core.Tests.Downloads;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// S8.2.3: the check of the client folder's programs before each Dock session.
public sealed class ClientCheckTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<ClientWorkspace> InstalledAsync()
    {
        var workspace = ClientWorkspace.WithStandardBuild();
        Assert.True((await workspace.InstallAsync(token: Token)).IsReady);
        return workspace;
    }

    [Fact]
    public async Task AnUnchangedClientFolderPassesAndNothingIsWritten()
    {
        using var workspace = await InstalledAsync();
        workspace.WriteOwnFiles();
        var files = new StoppingClientFolderFiles();

        var result = await workspace.CheckAsync(files: files, token: Token);

        Assert.True(result.MayStart, result.Reason);
        Assert.Equal((3, 0, 0, 0), (result.Checked, result.Repaired, result.Deleted, result.Links));
        Assert.Empty(files.Steps);
    }

    [Fact]
    public async Task ABuildThatIsNotUnpackedMayNotStart()
    {
        using var workspace = ClientWorkspace.WithStandardBuild();

        var result = await workspace.CheckAsync(token: Token);

        Assert.False(result.MayStart);
        Assert.Equal(ClientInstallRefusal.NotUnpacked, result.Refusal);
    }

    [Fact]
    public async Task ChangedAndMissingProgramsAreUnpackedAgain()
    {
        using var workspace = await InstalledAsync();
        workspace.WriteInClient(ClientWorkspace.Library, "MZ library of build X");
        workspace.WriteInClient("only-in-1.dll", "no longer a program");
        Directory.Delete(workspace.InClient("bin"), recursive: true);

        var result = await workspace.CheckAsync(token: Token);

        Assert.True(result.MayStart, result.Reason);
        Assert.Equal(3, result.Repaired);
        Assert.Equal(0, result.Deleted);
        Assert.Equal(ClientWorkspace.StandardTree, workspace.ClientTree());
        Assert.False(Directory.Exists(workspace.Staging));
        Assert.Equal(0, (await workspace.CheckAsync(token: Token)).Repaired);
    }

    // A library may have any name, such as that of a codec, so the package says what a program is.
    [Fact]
    public async Task AProgramWithAnotherNameIsUnpackedAgainToo()
    {
        using var workspace = new ClientWorkspace();
        workspace.AddBuild(
            ClientWorkspace.Build,
            ClientWorkspace.LibraryContent,
            new ZipBuilder().Add(ClientWorkspace.Library, ClientWorkspace.LibraryContent).Add("codec.ax", "MZ codec").Add("other.ax", "MZ other").Build());
        Assert.True((await workspace.InstallAsync(token: Token)).IsReady);
        var tree = workspace.ClientTree();
        File.Delete(workspace.InClient("codec.ax"));
        workspace.WriteInClient("other.ax", "damaged");

        var result = await workspace.CheckAsync(token: Token);

        Assert.True(result.MayStart, result.Reason);
        Assert.Equal((3, 2), (result.Checked, result.Repaired));
        Assert.Equal(tree, workspace.ClientTree());
    }

    [Fact]
    public async Task AReadOnlyProgramIsUnpackedAgainAndAReadOnlyExtraOneIsDeleted()
    {
        using var workspace = await InstalledAsync();
        workspace.WriteInClient("only-in-1.dll", "MZ changed");
        workspace.WriteInClient("extra.dll", "MZ extra");
        File.SetAttributes(workspace.InClient("only-in-1.dll"), FileAttributes.ReadOnly);
        File.SetAttributes(workspace.InClient("extra.dll"), FileAttributes.ReadOnly);

        var result = await workspace.CheckAsync(token: Token);

        Assert.True(result.MayStart, result.Reason);
        Assert.Equal((1, 1), (result.Repaired, result.Deleted));
        Assert.Equal(ClientWorkspace.StandardTree, workspace.ClientTree());
    }

    [Fact]
    public async Task ARepairMarksBothStorageFoldersAgain()
    {
        using var workspace = await InstalledAsync();
        await workspace.CheckAsync(token: Token);
        Assert.Equal([1, 1], workspace.Marks.Marks.Values);
        File.Delete(workspace.InClient("only-in-1.dll"));

        Assert.Equal(1, (await workspace.CheckAsync(token: Token)).Repaired);

        Assert.Equal([2, 2], workspace.Marks.Marks.Values);
    }

    [Fact]
    public async Task AListedDataFileIsComparedOnlyWhenItBecameAProgram()
    {
        using var workspace = await InstalledAsync();
        workspace.WriteInClient("resource/text.txt", "changed by the client");

        Assert.Equal(0, (await workspace.CheckAsync(token: Token)).Repaired);
        Assert.Contains("resource/text.txt=changed by the client", workspace.ClientTree());

        workspace.WriteInClient("resource/text.txt", "MZ a program now");

        Assert.Equal(1, (await workspace.CheckAsync(token: Token)).Repaired);
        Assert.Equal(ClientWorkspace.StandardTree, workspace.ClientTree());
    }

    [Fact]
    public async Task AProgramThatTheListDoesNotNameIsDeletedWhateverItsName()
    {
        using var workspace = await InstalledAsync();
        workspace.WriteOwnFiles();
        workspace.WriteInClient("version.dll", "MZ planted");
        workspace.WriteInClient("bin/steam.exe", "MZ planted");
        workspace.WriteInClient("notes.txt", "MZ planted under a harmless name");
        workspace.WriteInClient("logs/deep/no-extension", "MZ");
        workspace.WriteInClient("text.dll", "This only has a library's name.");
        workspace.WriteInClient("m", "M");

        var result = await workspace.CheckAsync(token: Token);

        Assert.True(result.MayStart, result.Reason);
        Assert.Equal(4, result.Deleted);
        Assert.Equal(
            ClientWorkspace.Sorted(
            [
                .. ClientWorkspace.StandardTree, .. ClientWorkspace.OwnFiles, "text.dll=This only has a library's name.", "m=M",
            ]),
            workspace.ClientTree());
    }

    // Where the file system tells the two names apart, as the device's does, the twin is a second file,
    // which no list names. Elsewhere it is the program itself, which changed.
    [Fact]
    public async Task ATwinOfAProgramInAnotherCaseDoesNotStay()
    {
        using var workspace = await InstalledAsync();
        var twin = workspace.InClient("SteamClient64.dll");
        var isTheProgram = File.Exists(twin);
        await File.WriteAllTextAsync(twin, "MZ twin", Token);

        var result = await workspace.CheckAsync(token: Token);

        Assert.True(result.MayStart);
        Assert.Equal(isTheProgram ? (0, 1) : (1, 0), (result.Deleted, result.Repaired));
        Assert.Equal(ClientWorkspace.StandardTree, workspace.ClientTree());
    }

    // The check removes nothing of what blocks it, but it makes the build not ready, so that the next
    // unpacking runs and clears the place.
    [Theory]
    [InlineData("only-in-1.dll", "only-in-1.dll/deep/own.txt")]
    [InlineData("bin/helper.dll", "bin/helper.dll/own.txt")]
    [InlineData("bin", "bin")]
    public async Task SomethingInAProgramsPlaceRefusesTheSessionUntilTheNextUnpacking(string removed, string planted)
    {
        using var workspace = await InstalledAsync();
        workspace.WriteOwnFiles();
        if (Directory.Exists(workspace.InClient(removed)))
        {
            Directory.Delete(workspace.InClient(removed), recursive: true);
        }
        else
        {
            File.Delete(workspace.InClient(removed));
        }

        workspace.WriteInClient(planted, "own");

        Assert.Equal(ClientInstallRefusal.PlaceTaken, (await workspace.CheckAsync(token: Token)).Refusal);
        Assert.True(File.Exists(workspace.InClient(planted)));
        Assert.Equal(ClientInstallRefusal.NotUnpacked, (await workspace.StateAsync()).Refusal);

        Assert.True((await workspace.InstallAsync(token: Token)).Unpacked);

        Assert.True((await workspace.CheckAsync(token: Token)).MayStart);
        Assert.Equal(ClientWorkspace.Sorted([.. ClientWorkspace.StandardTree, .. ClientWorkspace.OwnFiles]), workspace.ClientTree());
    }

    // What takes the place of a data file does not matter to a session.
    [Fact]
    public async Task AFolderInADataFilesPlaceIsLeftAlone()
    {
        using var workspace = await InstalledAsync();
        File.Delete(workspace.InClient("resource/text.txt"));
        workspace.WriteInClient("resource/text.txt/own.txt", "own");

        Assert.True((await workspace.CheckAsync(token: Token)).MayStart);
        Assert.True(File.Exists(workspace.InClient("resource/text.txt/own.txt")));
    }

    [Theory]
    [InlineData(true, ClientInstallRefusal.PackageMissing)]
    [InlineData(false, ClientInstallRefusal.PackageMismatch)]
    public async Task ARepairNeedsTheVerifiedPackage(bool delete, ClientInstallRefusal refusal)
    {
        using var workspace = await InstalledAsync();
        File.Delete(workspace.InClient("only-in-1.dll"));
        var package = Path.Combine(workspace.BuildFolder(), "package-0.zip");
        if (delete)
        {
            File.Delete(package);
        }
        else
        {
            await File.AppendAllTextAsync(package, "x", Token);
        }

        var result = await workspace.CheckAsync(token: Token);

        Assert.False(result.MayStart);
        Assert.Equal(refusal, result.Refusal);
    }

    // Puts a changed list on storage, with a marker to match, as a program that knows the forms could.
    private static async Task<string> ForgeListAsync(ClientWorkspace workspace, Func<ClientFileList, IReadOnlyList<ClientFile>> change)
    {
        var list = ClientFileList.TryParse(await File.ReadAllBytesAsync(workspace.ListOf(), Token))!;
        var bytes = new ClientFileList(list.BuildId, list.Packages, change(list)).Write();
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        await File.WriteAllBytesAsync(workspace.ListOf(), bytes, Token);
        await File.WriteAllBytesAsync(workspace.Marker, ClientMarker.Write(list.BuildId, hash), Token);
        return hash;
    }

    [Fact]
    public async Task AForgedListThatNamesAPlantedProgramIsNotUsed()
    {
        using var workspace = await InstalledAsync();
        workspace.WriteInClient("version.dll", "MZ planted");
        var planted = await File.ReadAllBytesAsync(workspace.InClient("version.dll"), Token);
        await ForgeListAsync(workspace, list =>
        [
            .. list.Files,
            new ClientFile("version.dll", planted.Length, Convert.ToHexStringLower(SHA256.HashData(planted)), true, "package-0.zip"),
        ]);

        Assert.Equal(ClientInstallRefusal.NotUnpacked, (await workspace.CheckAsync(token: Token)).Refusal);
        Assert.True((await workspace.InstallAsync(token: Token)).Unpacked);
        Assert.Equal(1, (await workspace.CheckAsync(token: Token)).Deleted);
        Assert.Equal(ClientWorkspace.StandardTree, workspace.ClientTree());
    }

    // The pin of a list that the packages do not give, which only a mistake in the pin table makes.
    [Fact]
    public async Task AListPinThatDoesNotBelongToThePackagesRefusesTheRepair()
    {
        using var workspace = await InstalledAsync();
        var right = ClientPinMaker.ListHashOf(await File.ReadAllBytesAsync(workspace.ListOf(), Token));
        var wrong = await ForgeListAsync(
            workspace, list => [.. list.Files.Select(file => file.Path == "only-in-1.dll" ? file with { Sha256 = new string('0', 64) } : file)]);
        workspace.ChangePins = pins => pins.Replace(right, wrong, StringComparison.Ordinal);

        Assert.Equal(ClientInstallRefusal.ListMismatch, (await workspace.CheckAsync(token: Token)).Refusal);

        File.Delete(workspace.Marker);
        Assert.Equal(ClientInstallRefusal.ListMismatch, (await workspace.InstallAsync(token: Token)).Refusal);
        Assert.False(File.Exists(workspace.Marker));
    }

    [Fact]
    public async Task AStopAfterAnyStepOfARepairIsRepairedByTheNextCheck()
    {
        for (var steps = 0; ; steps++)
        {
            using var workspace = await InstalledAsync();
            workspace.WriteOwnFiles();
            workspace.WriteInClient(ClientWorkspace.Library, "MZ changed");
            File.Delete(workspace.InClient("bin/helper.dll"));
            workspace.WriteInClient("planted.dll", "MZ planted");
            var files = new StoppingClientFolderFiles(steps);

            var result = await workspace.CheckAsync(files: files, token: Token);

            if (!files.Stopped)
            {
                Assert.True(steps > 6, $"Only {steps} steps.");
                break;
            }

            // Only the removal of the staging folder may fail without a refusal.
            Assert.Equal(result.MayStart, files.Steps.Count(step => step.Operation == "move") == 2);
            Assert.True((await workspace.CheckAsync(token: Token)).MayStart);
            Assert.Equal(ClientWorkspace.Sorted([.. ClientWorkspace.StandardTree, .. ClientWorkspace.OwnFiles]), workspace.ClientTree());
        }
    }

    [Fact]
    public async Task ACancelledCheckIsRepeatedByTheNext()
    {
        using var workspace = await InstalledAsync();
        workspace.WriteInClient(ClientWorkspace.Library, "MZ changed");
        using var source = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => workspace.CheckAsync(files: new StoppingClientFolderFiles(onStep: _ => source.Cancel()), token: source.Token));

        Assert.Equal(1, (await workspace.CheckAsync(token: Token)).Repaired);
        Assert.Equal(ClientWorkspace.StandardTree, workspace.ClientTree());
    }

    // Whatever its name: a link to a folder gives every program behind it a path in the client folder.
    [Theory]
    [InlineData("plugins")]
    [InlineData("codec.ax")]
    [InlineData("planted.dll")]
    [InlineData("logs/planted.EXE")]
    public async Task ALinkRefusesTheSessionUntilTheNextUnpackingRemovesIt(string name)
    {
        using var workspace = await InstalledAsync();
        Directory.CreateDirectory(workspace.Outside);
        await File.WriteAllTextAsync(Path.Combine(workspace.Outside, "outside.dll"), "MZ outside", Token);
        Directory.CreateDirectory(Path.GetDirectoryName(workspace.InClient(name))!);
        if (!LinkSupport.TryCreateFolderLink(workspace.InClient(name), workspace.Outside))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        var result = await workspace.CheckAsync(token: Token);

        Assert.False(result.MayStart);
        Assert.Equal(ClientInstallRefusal.LinkInTheWay, result.Refusal);
        Assert.Equal(1, result.Links);
        Assert.True(Directory.Exists(workspace.InClient(name)));

        Assert.True((await workspace.InstallAsync(token: Token)).Unpacked);

        Assert.True((await workspace.CheckAsync(token: Token)).MayStart);
        Assert.False(Directory.Exists(workspace.InClient(name)));
        Assert.Equal(["outside.dll=MZ outside"], ClientWorkspace.TreeOf(workspace.Outside));
    }

    // Wine keeps a link as a file or an empty folder with a question mark at the end of its name.
    [Theory]
    [InlineData("version.dll?", nameof(ClientFolderKind.File))]
    [InlineData("version.dll?", nameof(ClientFolderKind.Folder))]
    [InlineData("STEAMCLIENT64.dll?", nameof(ClientFolderKind.File))]
    [InlineData("plugins?", nameof(ClientFolderKind.Folder))]
    public async Task ALinkThatWineKeepsRefusesTheSessionUntilTheNextUnpackingRemovesIt(string name, string kind)
    {
        using var workspace = await InstalledAsync();
        var files = new ExtraClientFolderFiles(workspace.Client, (name, Enum.Parse<ClientFolderKind>(kind), null));

        var result = await workspace.CheckAsync(files: files, token: Token);

        Assert.Equal((ClientInstallRefusal.LinkInTheWay, 1), (result.Refusal, result.Links));
        Assert.Empty(files.Deleted);
        Assert.True((await workspace.InstallAsync(files: files, token: Token)).Unpacked);
        Assert.Equal([$"link {name}"], files.Deleted);
        Assert.True((await workspace.CheckAsync(files: files, token: Token)).MayStart);
    }

    // The client's own folders are not looked at, whatever they are.
    [Theory]
    [InlineData("userdata?", nameof(ClientFolderKind.Folder))]
    [InlineData("SteamApps", nameof(ClientFolderKind.Link))]
    public async Task ALinkInThePlaceOfTheClientsOwnFolderIsLeftAlone(string name, string kind)
    {
        using var workspace = await InstalledAsync();
        var files = new ExtraClientFolderFiles(workspace.Client, (name, Enum.Parse<ClientFolderKind>(kind), "elsewhere"));

        Assert.True((await workspace.CheckAsync(files: files, token: Token)).MayStart);
        File.Delete(workspace.Marker);
        Assert.True((await workspace.InstallAsync(files: files, token: Token)).Unpacked);

        Assert.Empty(files.Deleted);
    }

    [Fact]
    public async Task ALinkedFolderOnTheWayToAProgramRefusesTheSession()
    {
        using var workspace = await InstalledAsync();
        Directory.Move(workspace.InClient("bin"), workspace.Outside);
        if (!LinkSupport.TryCreateFolderLink(workspace.InClient("bin"), workspace.Outside))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        Assert.Equal(ClientInstallRefusal.LinkInTheWay, (await workspace.CheckAsync(token: Token)).Refusal);
    }

    [Fact]
    public async Task ALinkedFolderOnTheWayToADataFileRefusesTheSession()
    {
        using var workspace = await InstalledAsync();
        Directory.Move(workspace.InClient("resource"), workspace.Outside);
        if (!LinkSupport.TryCreateFolderLink(workspace.InClient("resource"), workspace.Outside))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        var result = await workspace.CheckAsync(token: Token);

        Assert.Equal((ClientInstallRefusal.LinkInTheWay, 1), (result.Refusal, result.Links));
    }

    [Fact]
    public async Task ALinkToAFileWithAProgramsNameRefusesTheSession()
    {
        using var workspace = await InstalledAsync();
        await File.WriteAllTextAsync(workspace.Outside, "MZ outside", Token);
        if (!LinkSupport.TryCreateFileLink(workspace.InClient("planted.dll"), workspace.Outside))
        {
            Assert.Skip("This system does not let the test create a link to a file.");
        }

        Assert.Equal(ClientInstallRefusal.LinkInTheWay, (await workspace.CheckAsync(token: Token)).Refusal);
        Assert.True((await workspace.InstallAsync(token: Token)).Unpacked);
        Assert.False(File.Exists(workspace.InClient("planted.dll")));
        Assert.True(File.Exists(workspace.Outside));
    }
}
