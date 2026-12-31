// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Downloads;
using Paneport.Core.Tests.Launch;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Launch.SteamFactsSamples;

namespace Paneport.Core.Tests.Library;

// S8.6.1: facts.json beside the installed manifests (library-and-downloads.md section 6): it reads
// back as written, it counts only for exactly the manifests that lie beside it, and a file that
// cannot be taken whole says nothing.
public sealed class InstalledSteamFactsFileTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static InstalledSteamFacts Sample() => new(
        InstalledSteamFactsFile.CurrentFormat,
        [new InstalledSteamDepot(4_100_000_101, 7, true), new InstalledSteamDepot(4_100_000_102, 9_000_000_000_000_000_001, null)],
        new SteamAppFacts(
            true,
            true,
            new SteamCegKeys(SteamKeyState.Found, SteamKeyState.NotFound, SteamKeyState.NotRead),
            [Option(type: "default", description: "Play", otherConditions: [new("realm", "x")], otherParts: [new("nameloc", null)])]),
        ["Bin/Lantern.exe"],
        ["Data"]);

    private static async Task<(TemporaryFolder Folder, string Path)> WrittenAsync(InstalledSteamFacts facts)
    {
        var folder = new TemporaryFolder();
        await InstalledSteamFactsFile.WriteAsync(new PhysicalFileSystem(), folder.Path, facts, Token);
        foreach (var depot in facts.Depots)
        {
            await File.WriteAllBytesAsync(folder.FileOf(DownloadFolder.ManifestNameOf(new DepotVersion(1, depot.DepotId, depot.ManifestId))), [1], Token);
        }

        return (folder, folder.FileOf(InstalledSteamFactsFile.FileName));
    }

    private static Task<InstalledSteamFacts?> ReadAsync(TemporaryFolder folder) =>
        InstalledSteamFactsFile.ReadAsync(new PhysicalFileSystem(), folder.Path, Token);

    [Fact]
    public async Task TheFactsReadBackAsTheyWereWritten()
    {
        var (folder, path) = await WrittenAsync(Sample());
        using (folder)
        {
            var read = await ReadAsync(folder);

            Assert.NotNull(read);
            Assert.Equal(Sample().Depots, read.Depots);
            Assert.True(read.Steam.MissingToken);
            Assert.Equal(Sample().Steam.Keys, read.Steam.Keys);
            var option = Assert.Single(read.Steam.Launch);
            Assert.Equal(("bin/lantern.exe", "default", "Play", null), (option.Executable, option.Type, option.Description, option.Arguments));
            Assert.Equal([new SteamLaunchPart("realm", "x")], option.OtherConditions);
            Assert.Equal([new SteamLaunchPart("nameloc", null)], option.OtherParts);
            Assert.Equal(["Bin/Lantern.exe"], read.Installed.Files);
            Assert.Equal(["Data"], read.Installed.Folders);
            Assert.Contains("\"cegPublicKey\":\"Found\"", await File.ReadAllTextAsync(path, Token), StringComparison.Ordinal);
            Assert.False(File.Exists(path + ".tmp"));
        }
    }

    [Fact]
    public async Task WithoutAFileThereAreNoFacts()
    {
        using var folder = new TemporaryFolder();

        Assert.Null(await ReadAsync(folder));
        Assert.Null(await InstalledSteamFactsFile.ReadAsync(new PhysicalFileSystem(), folder.FileOf("nowhere"), Token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("{\"format\":1}")]
    [InlineData("{\"format\":1,\"depots\":[],\"programs\":[],\"folders\":[]}")]
    [InlineData("{\"format\":1,\"depots\":[null],\"steam\":{},\"programs\":[],\"folders\":[]}")]
    [InlineData("{\"format\":1,\"depots\":[],\"steam\":{},\"programs\":[],\"folders\":[]}")]
    public async Task ADamagedFileSaysNothing(string text)
    {
        using var folder = new TemporaryFolder();
        await File.WriteAllTextAsync(folder.FileOf(InstalledSteamFactsFile.FileName), text, Token);

        Assert.Null(await ReadAsync(folder));
    }

    [Theory]
    [InlineData("\"format\":1", "\"format\":2")]
    [InlineData("\"cegPublicKey\":\"Found\"", "\"cegPublicKey\":7")]
    [InlineData("\"cegPublicKey\":\"Found\"", "\"cegPublicKey\":\"Maybe\"")]
    [InlineData("\"programs\":[\"Bin/Lantern.exe\"]", "\"programs\":[null]")]
    [InlineData("\"folders\":[\"Data\"]", "\"folders\":null")]
    [InlineData("\"name\":\"realm\"", "\"name\":null")]
    public async Task ANewerFileOrOneWithAMemberThatNoVersionWroteSaysNothing(string from, string to)
    {
        var (folder, path) = await WrittenAsync(Sample());
        using (folder)
        {
            var text = await File.ReadAllTextAsync(path, Token);
            Assert.Contains(from, text, StringComparison.Ordinal);
            await File.WriteAllTextAsync(path, text.Replace(from, to, StringComparison.Ordinal), Token);

            Assert.Null(await ReadAsync(folder));
        }
    }

    [Fact]
    public async Task AFileThatIsTooLargeSaysNothing()
    {
        var (folder, path) = await WrittenAsync(Sample());
        using (folder)
        {
            await File.AppendAllTextAsync(path, new string(' ', InstalledSteamFactsFile.MaxBytes), Token);

            Assert.Null(await ReadAsync(folder));
        }
    }

    [Fact]
    public async Task AFileThatCannotBeReadSaysNothing()
    {
        var (folder, _) = await WrittenAsync(Sample());
        using (folder)
        {
            var files = new FailingFileSystem { BeforeRead = static _ => throw new IOException("locked") };

            Assert.Null(await InstalledSteamFactsFile.ReadAsync(files, folder.Path, Token));
        }
    }

    [Fact]
    public async Task TheFactsCountOnlyWhileExactlyTheirManifestsLieBesideThem()
    {
        var (folder, _) = await WrittenAsync(Sample());
        using (folder)
        {
            var other = folder.FileOf("4100000103-1.manifest");
            await File.WriteAllBytesAsync(other, [1], Token);
            Assert.Null(await ReadAsync(folder));
            File.Delete(other);
            await File.WriteAllBytesAsync(folder.FileOf("notes.txt"), [1], Token);
            Assert.NotNull(await ReadAsync(folder));

            // An update took one away, and then put another version in its place.
            File.Delete(folder.FileOf("4100000101-7.manifest"));
            Assert.Null(await ReadAsync(folder));
            await File.WriteAllBytesAsync(folder.FileOf("4100000101-8.manifest"), [1], Token);
            Assert.Null(await ReadAsync(folder));
        }
    }

    [Fact]
    public async Task AWriteThatFailsLeavesTheFileThatWasThere()
    {
        var (folder, path) = await WrittenAsync(Sample());
        using (folder)
        {
            var before = await File.ReadAllBytesAsync(path, Token);
            var files = new FailingFileSystem { BeforeWrite = static _ => throw new IOException("full") };

            await Assert.ThrowsAsync<IOException>(() => InstalledSteamFactsFile.WriteAsync(files, folder.Path, Sample() with { Programs = [] }, Token));

            Assert.Equal(before, await File.ReadAllBytesAsync(path, Token));
        }
    }

    [Fact]
    public void TheSpellingsAreThoseOnTheDiskOfWhatTheManifestsAndTheOptionsName()
    {
        using var folder = new TemporaryFolder();
        var depot = new SyntheticDepot()
            .AddFile("bin\\lantern.exe", 10)
            .AddFile("bin\\data\\a.pak", 10)
            .AddFolder("saves");
        // The disk keeps the letter case of an earlier version, and holds a file of the player's.
        Directory.CreateDirectory(folder.FileOf("Bin/Data"));
        Directory.CreateDirectory(folder.FileOf("saves"));
        File.WriteAllText(folder.FileOf("Bin/Lantern.EXE"), "x");
        File.WriteAllText(folder.FileOf("Bin/mine.exe"), "x");

        var (programs, folders) = InstalledSteamFactsFile.SpellingsOf(
            folder.Path,
            [depot.Manifest()],
            [
                Option("bin\\lantern.exe", workingDirectory: "BIN\\data\\"),
                Option("BIN/LANTERN.EXE", workingDirectory: "saves"),
                Option("bin\\mine.exe", workingDirectory: "bin\\nothing"),
                Option("..\\lantern.exe", workingDirectory: ".."),
                Option(executable: null),
            ]);

        Assert.Equal(["Bin/Lantern.EXE"], programs);
        Assert.Equal(["Bin/Data", "saves"], folders);
    }

    [Fact]
    public void AProgramThatIsNotOnTheDiskOrLiesBehindALinkHasNoSpelling()
    {
        using var folder = new TemporaryFolder();
        using var outside = new TemporaryFolder();
        File.WriteAllText(outside.FileOf("lantern.exe"), "x");
        var depot = new SyntheticDepot().AddFile("linked\\lantern.exe", 10).AddFile("bin\\gone.exe", 10);
        if (!LinkSupport.TryCreateFolderLink(folder.FileOf("linked"), outside.Path))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        var (programs, _) = InstalledSteamFactsFile.SpellingsOf(
            folder.Path, [depot.Manifest()], [Option("linked\\lantern.exe"), Option("bin\\gone.exe")]);

        Assert.Empty(programs);
    }
}
