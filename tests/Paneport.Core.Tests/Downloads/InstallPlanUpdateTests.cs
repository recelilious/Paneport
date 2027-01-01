// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;

namespace Paneport.Core.Tests.Downloads;

// S7.1.6: the plan of an update holds only what changed, leaves the user's files alone, knows what to
// delete and where the installed files hold chunks that it needs again (section 11).
public sealed class InstallPlanUpdateTests
{
    [Fact]
    public void OnlyNewChangedAndMissingFilesAreInThePlan()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1)
            .AddFile("same.bin", 3000, seed: 1)
            .AddFile("changed.bin", 3000, seed: 2)
            .AddFile("missing.bin", 3000, seed: 3)
            .AddFile("short.dll", 3000, seed: 4);
        old.WriteTo(folder.Path);
        File.Delete(folder.FileOf("missing.bin"));
        File.WriteAllBytes(folder.FileOf("short.dll"), new byte[10]);
        var current = new SyntheticDepot(manifestId: 2)
            .AddFile("same.bin", 3000, seed: 1)
            .AddFile("changed.bin", 3000, seed: 20)
            .AddFile("missing.bin", 3000, seed: 3)
            .AddFile("short.dll", 3000, seed: 4)
            .AddFile("new.bin", 100, seed: 5);

        var plan = UpdatePlan(folder.Path, [old], current);

        Assert.Equal(["changed.bin", "missing.bin", "short.dll", "new.bin"], plan.Files.Select(static f => f.Path));
        Assert.Equal(3000 + 3000 + 3000 + 100, plan.TotalBytes);
        Assert.Equal(0, plan.SkippedUserFiles);
    }

    // A game may write its progress over a file that it came with. Where both versions give the file alike, the
    // update leaves it, whatever its size. A missing one, and with another size a program and steam_appid.txt,
    // which a start without Steam compares, are written again.
    [Theory]
    [InlineData("profile.sav", 3100, false)]
    [InlineData("profile.sav", 2900, false)]
    [InlineData("profile.sav", 0, false)]
    [InlineData("data\\settings.ini", 3100, false)]
    [InlineData("profile.sav", null, true)]
    [InlineData("game.exe", 3100, true)]
    [InlineData("bin\\Engine.DLL", 2900, true)]
    [InlineData("filter.Sys", 0, true)]
    [InlineData("steam_appid.txt", 3, true)]
    [InlineData("bin\\Steam_AppId.TXT", 3100, true)]
    [InlineData("bin\\my_steam_appid.txt", 3100, false)]
    public void AFileThatBothVersionsGiveAlikeIsLeftAloneWhateverItsSize(string name, int? size, bool written)
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile(name, 3000, seed: 1);
        old.WriteTo(folder.Path);
        var file = folder.FileOf(name.Replace('\\', '/'));
        Assert.True(File.Exists(file));
        if (size is { } length)
        {
            File.WriteAllBytes(file, new byte[length]);
        }
        else
        {
            File.Delete(file);
        }

        var current = new SyntheticDepot(manifestId: 2).AddFile(name, 3000, seed: 1).AddFile("new.bin", 100, seed: 5);

        var plan = UpdatePlan(folder.Path, [old], current);

        Assert.Equal(written ? 2 : 1, plan.Files.Count);
        Assert.Equal(written ? 3100 : 100, plan.TotalBytes);
    }

    [Fact]
    public void AFileWithTheSameSizeButOtherChunksHasChanged()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("a.bin", 2000, seed: 1);
        old.WriteTo(folder.Path);
        var current = new SyntheticDepot(manifestId: 2).AddFile("a.bin", 2000, seed: 1, chunkSize: 500);

        var plan = UpdatePlan(folder.Path, [old], current);

        Assert.Single(plan.Files);
        Assert.Equal(4, plan.Chunks.Count);
    }

    [Fact]
    public void AnUnchangedTreeGivesAnEmptyPlan()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("a\\b.bin", 2000).AddFolder("empty");
        old.WriteTo(folder.Path);
        var current = new SyntheticDepot(manifestId: 2).AddFile("a\\b.bin", 2000).AddFolder("empty");

        var plan = UpdatePlan(folder.Path, [old], current);

        Assert.Empty(plan.Files);
        Assert.Empty(plan.Chunks);
        Assert.Equal(0, plan.TotalBytes);
        Assert.Empty(plan.Deletions.Files);
        Assert.Empty(plan.Deletions.Folders);
    }

    [Fact]
    public void AUserConfigurationFileThatExistsIsLeftAloneAndCounted()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1)
            .AddFile("config.ini", 100, seed: 1, userConfig: true)
            .AddFile("gone.ini", 100, seed: 2, userConfig: true)
            .AddFile("fresh.ini", 100, seed: 3, userConfig: true);
        old.WriteTo(folder.Path);
        File.WriteAllBytes(folder.FileOf("config.ini"), [1, 2, 3]);
        File.Delete(folder.FileOf("fresh.ini"));
        var current = new SyntheticDepot(manifestId: 2)
            .AddFile("config.ini", 120, seed: 10, userConfig: true)
            .AddFile("fresh.ini", 100, seed: 3, userConfig: true)
            .AddFile("brand-new.ini", 30, seed: 4, userConfig: true);

        var plan = UpdatePlan(folder.Path, [old], current);

        Assert.Equal(["fresh.ini", "brand-new.ini"], plan.Files.Select(static f => f.Path));
        Assert.Equal(1, plan.SkippedUserFiles);
        Assert.Empty(plan.Deletions.Files);
    }

    [Fact]
    public void AUserConfigurationFileThatTheNewVersionDropsIsNotDeleted()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("config.ini", 100, userConfig: true).AddFile("old.bin", 10);
        old.WriteTo(folder.Path);
        var current = new SyntheticDepot(manifestId: 2).AddFile("other.bin", 10, seed: 9);

        var plan = UpdatePlan(folder.Path, [old], current);

        Assert.Equal(["old.bin"], plan.Deletions.Files);
    }

    [Fact]
    public void FilesOnlyTheOldManifestsNameAreDeletedAndTheirFoldersListedDeepestFirst()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1)
            .AddFile("keep\\a.bin", 10, seed: 1)
            .AddFile("gone\\deep\\b.bin", 10, seed: 2)
            .AddFile("gone\\c.bin", 10, seed: 3)
            .AddFolder("emptyold");
        old.WriteTo(folder.Path);
        var current = new SyntheticDepot(manifestId: 2).AddFile("keep\\a.bin", 10, seed: 1);

        var plan = UpdatePlan(folder.Path, [old], current);

        Assert.Equal(["gone/c.bin", "gone/deep/b.bin"], plan.Deletions.Files.Order(StringComparer.Ordinal));
        Assert.Equal(["gone/deep", "emptyold", "gone"], plan.Deletions.Folders);
        Assert.Empty(plan.Files);
    }

    [Fact]
    public void AFolderThatTheNewManifestsStillHaveIsNotListedForDeletion()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("a\\b\\c.bin", 10);
        old.WriteTo(folder.Path);
        var current = new SyntheticDepot(manifestId: 2).AddFolder("a\\b");

        var plan = UpdatePlan(folder.Path, [old], current);

        Assert.Equal(["a/b/c.bin"], plan.Deletions.Files);
        Assert.Empty(plan.Deletions.Folders);
    }

    [Fact]
    public void AFileThatBecomesAFolderIsAllowedInAnUpdate()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("a", 10);
        old.WriteTo(folder.Path);
        var current = new SyntheticDepot(manifestId: 2).AddFile("a\\b.bin", 10, seed: 2);

        var plan = UpdatePlan(folder.Path, [old], current);

        Assert.Equal(["a/b.bin"], plan.Files.Select(static f => f.Path));
        Assert.Equal(["a"], plan.Deletions.Files);
    }

    [Fact]
    public void AnUpdateStartsWithTheSpellingsOfTheInstalledFiles()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("Data\\Level.DAT", 10, seed: 1).AddFile("Data\\keep.bin", 10, seed: 3);
        old.WriteTo(folder.Path);
        var current = new SyntheticDepot(manifestId: 2)
            .AddFile("data\\level.dat", 20, seed: 2)
            .AddFile("DATA\\new.bin", 5, seed: 4)
            .AddFile("data\\keep.bin", 10, seed: 3);

        var plan = UpdatePlan(folder.Path, [old], current);

        Assert.Equal(["Data/Level.DAT", "Data/new.bin"], plan.Files.Select(static f => f.Path));
        Assert.Equal(["Data"], plan.Folders);
        Assert.Empty(plan.Deletions.Files);
        Assert.Empty(plan.Deletions.Folders);
    }

    [Fact]
    public void TheInstalledSpellingIsUsedToAskForTheSizeOfAFile()
    {
        var asked = new List<string>();
        var old = new SyntheticDepot(manifestId: 1).AddFile("Data\\A.bin", 10);
        var installed = new InstalledFiles([old.Manifest()], path =>
        {
            asked.Add(path);
            return 10;
        });

        InstallPlan.Create([new SyntheticDepot(manifestId: 2).AddFile("data\\a.bin", 10).Manifest()], installed);

        Assert.All(asked, path => Assert.Equal("Data/A.bin", path));
        Assert.NotEmpty(asked);
    }

    [Fact]
    public void ChunksThatInstalledFilesHaveAreFoundWithTheirPlaces()
    {
        using var folder = new TemporaryFolder();
        var kept = SyntheticDepot.Bytes(600, 1);
        var other = SyntheticDepot.Bytes(400, 2);
        var old = new SyntheticDepot(manifestId: 1).AddPieces("old.bin", kept, other);
        old.WriteTo(folder.Path);
        var current = new SyntheticDepot(manifestId: 2)
            .AddPieces("moved.bin", SyntheticDepot.Bytes(50, 3), kept)
            .AddPieces("fresh.bin", SyntheticDepot.Bytes(70, 4));

        var plan = UpdatePlan(folder.Path, [old], current);

        var keptChunk = plan.Chunks.Single(c => c.Length == 600);
        var fresh = plan.Chunks.Single(c => c.Length == 70);
        Assert.Equal([new InstalledPlace("old.bin", 0)], plan.InstalledPlacesOf(keptChunk));
        Assert.Empty(plan.InstalledPlacesOf(fresh));
    }

    [Fact]
    public void AnInstalledFileWithAnotherSizeIsNotAPlaceForChunks()
    {
        using var folder = new TemporaryFolder();
        var kept = SyntheticDepot.Bytes(600, 1);
        var old = new SyntheticDepot(manifestId: 1).AddPieces("old.bin", kept);
        old.WriteTo(folder.Path);
        File.AppendAllText(folder.FileOf("old.bin"), "x");
        var current = new SyntheticDepot(manifestId: 2).AddPieces("new.bin", kept);

        var plan = UpdatePlan(folder.Path, [old], current);

        Assert.Empty(plan.InstalledPlacesOf(plan.Chunks[0]));
    }

    [Fact]
    public void ASecondDepotOfTheOldManifestsIsReplacedLikeAtInstall()
    {
        using var folder = new TemporaryFolder();
        var first = new SyntheticDepot(4_100_000_101, 1).AddFile("a.bin", 10, seed: 1);
        var second = new SyntheticDepot(4_100_000_102, 1).AddFile("A.bin", 20, seed: 2);
        first.WriteTo(folder.Path);
        File.WriteAllBytes(folder.FileOf("a.bin"), second.ContentOf("A.bin"));

        var plan = UpdatePlan(folder.Path, [first, second], second);

        Assert.Empty(plan.Files);
    }

    [Fact]
    public void AnUpdateRefusesBadPathsAndChunksLikeAnInstall()
    {
        var old = new SyntheticDepot(manifestId: 1).AddFile("a.bin", 10);
        var installed = new InstalledFiles([old.Manifest()], _ => 10);
        var bad = new SyntheticDepot(manifestId: 2).AddFile("..\\a.bin", 10).Manifest();

        Assert.Throws<DownloadRefusedException>(() => InstallPlan.Create([bad], installed));
    }
}
