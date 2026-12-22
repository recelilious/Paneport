// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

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
        Assert.Equal((3, 0, 0, 0), (result.Checked, result.Repaired, result.Deleted, result.LinksSkipped));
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

    [Fact]
    public async Task ATwinOfAProgramInAnotherCaseIsDeleted()
    {
        using var workspace = await InstalledAsync();
        var twin = workspace.InClient("SteamClient64.dll");
        if (File.Exists(twin))
        {
            Assert.Skip("This file system does not tell names apart that differ in case only.");
        }

        await File.WriteAllTextAsync(twin, "MZ twin", Token);

        Assert.Equal(1, (await workspace.CheckAsync(token: Token)).Deleted);
        Assert.Equal(ClientWorkspace.StandardTree, workspace.ClientTree());
    }

    [Fact]
    public async Task AFolderInAProgramsPlaceRefusesTheSession()
    {
        using var workspace = await InstalledAsync();
        File.Delete(workspace.InClient("bin/helper.dll"));
        workspace.WriteInClient("bin/helper.dll/own.txt", "own");

        Assert.Equal(ClientInstallRefusal.PlaceTaken, (await workspace.CheckAsync(token: Token)).Refusal);
        Assert.True(File.Exists(workspace.InClient("bin/helper.dll/own.txt")));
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

    // A list that names another content than the verified package gives, with a marker to match.
    [Fact]
    public async Task AWrongListIsDroppedAndTheNextUnpackingWritesANewOne()
    {
        using var workspace = await InstalledAsync();
        var list = ClientFileList.TryParse(await File.ReadAllBytesAsync(workspace.ListOf(), Token))!;
        var files = list.Files.Select(file => file.Path == "only-in-1.dll" ? file with { Sha256 = new string('0', 64) } : file).ToList();
        var bytes = new ClientFileList(list.BuildId, list.Packages, files).Write();
        await File.WriteAllBytesAsync(workspace.ListOf(), bytes, Token);
        await File.WriteAllBytesAsync(
            workspace.Marker,
            ClientMarker.Write(list.BuildId, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes))),
            Token);

        Assert.Equal(ClientInstallRefusal.NotUnpacked, (await workspace.CheckAsync(token: Token)).Refusal);
        Assert.True((await workspace.InstallAsync(token: Token)).Unpacked);
        Assert.True((await workspace.CheckAsync(token: Token)).MayStart);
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

    [Theory]
    [InlineData("planted", true)]
    [InlineData("planted.dll", false)]
    [InlineData("logs/planted.EXE", false)]
    public async Task ALinkIsSkippedAndCountedAndOneWithAProgramsNameRefusesTheSession(string name, bool mayStart)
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

        Assert.Equal(mayStart, result.MayStart);
        Assert.Equal(mayStart ? null : ClientInstallRefusal.LinkInTheWay, result.Refusal);
        Assert.Equal(1, result.LinksSkipped);
        Assert.Equal(["outside.dll=MZ outside"], ClientWorkspace.TreeOf(workspace.Outside));
        Assert.True(Directory.Exists(workspace.InClient(name)));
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
    public async Task ALinkedFolderOnTheWayToADataFileIsSkipped()
    {
        using var workspace = await InstalledAsync();
        Directory.Move(workspace.InClient("resource"), workspace.Outside);
        if (!LinkSupport.TryCreateFolderLink(workspace.InClient("resource"), workspace.Outside))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        var result = await workspace.CheckAsync(token: Token);

        Assert.True(result.MayStart, result.Reason);
        Assert.Equal(1, result.LinksSkipped);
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
        Assert.True(File.Exists(workspace.Outside));
    }
}
