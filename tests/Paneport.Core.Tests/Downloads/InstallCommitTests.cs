// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using Paneport.Core.Downloads;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;

namespace Paneport.Core.Tests.Downloads;

// S7.1.3 and S7.1.6: the file part of the commit of an install and of an update (sections 10 and 11):
// each step is repeatable after a stop at any point, and nothing follows a link out of the title's
// folder.
public sealed class InstallCommitTests
{
    private static SyntheticDepot Game() =>
        new SyntheticDepot()
            .AddFile("bin\\game.exe", 3000, seed: 1)
            .AddFile("data\\a.pak", 2000, seed: 2)
            .AddFolder("empty");

    private static KeepAside Keep(TemporaryFolder folder, string target) => new(folder.FileOf("kept"), target, null);

    private static void Stage(TemporaryFolder folder, SyntheticDepot depot)
    {
        var plan = PlanOf(depot);
        using var staged = new DownloadFolder(new PhysicalFileSystem(), folder.FileOf("dl")).OpenStaging(plan);
        WriteAll(staged, plan, depot);
    }

    [Fact]
    public void AnInstallMovesTheFinishedTreeToTheTitlesFolder()
    {
        using var folder = new TemporaryFolder();
        var depot = Game();
        Stage(folder, depot);
        var target = folder.FileOf("library/steamapps/common/Game");

        InstallCommit.MoveInstall(folder.FileOf("dl/files"), target, targetIsLeftover: false, Keep(folder, target));

        Assert.False(Directory.Exists(folder.FileOf("dl/files")));
        Assert.Equal(depot.ContentOf("bin\\game.exe"), File.ReadAllBytes(Path.Combine(target, "bin", "game.exe")));
        Assert.True(Directory.Exists(Path.Combine(target, "empty")));
    }

    [Fact]
    public void AnInstallThatRunsAgainAfterTheMoveDoesNothing()
    {
        using var folder = new TemporaryFolder();
        Stage(folder, Game());
        var target = folder.FileOf("library/steamapps/common/Game");
        InstallCommit.MoveInstall(folder.FileOf("dl/files"), target, targetIsLeftover: false, Keep(folder, target));
        var before = ReadTree(target);

        InstallCommit.MoveInstall(folder.FileOf("dl/files"), target, targetIsLeftover: false, Keep(folder, target));
        InstallCommit.MoveInstall(folder.FileOf("dl/files"), target, targetIsLeftover: true, Keep(folder, target));

        AssertSameTree(before, ReadTree(target));
    }

    [Fact]
    public void ALeftoverTargetIsDeletedBeforeTheMove()
    {
        using var folder = new TemporaryFolder();
        var depot = Game();
        Stage(folder, depot);
        var target = folder.FileOf("library/steamapps/common/Game");
        Directory.CreateDirectory(Path.Combine(target, "old", "deeper"));
        File.WriteAllText(Path.Combine(target, "old", "deeper", "x.bin"), "x");
        File.WriteAllText(Path.Combine(target, "bin"), "a file where a folder goes");

        InstallCommit.MoveInstall(folder.FileOf("dl/files"), target, targetIsLeftover: true, Keep(folder, target));

        Assert.Equal(["bin/game.exe", "data/a.pak"], ReadTree(target).Keys);
    }

    [Fact]
    public void ALeftoverThatWasHalfDeletedByAStoppedRunIsFinished()
    {
        using var folder = new TemporaryFolder();
        Stage(folder, Game());
        var target = folder.FileOf("library/steamapps/common/Game");
        Directory.CreateDirectory(Path.Combine(target, "old"));

        InstallCommit.MoveInstall(folder.FileOf("dl/files"), target, targetIsLeftover: true, Keep(folder, target));

        Assert.False(Directory.Exists(Path.Combine(target, "old")));
        Assert.True(File.Exists(Path.Combine(target, "bin", "game.exe")));
    }

    [Fact]
    public void ATargetThatIsNotALeftoverIsMovedAsideAndNotDeleted()
    {
        using var folder = new TemporaryFolder();
        Stage(folder, Game());
        var target = folder.FileOf("library/steamapps/common/Game");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "mine.txt"), "mine");

        InstallCommit.MoveInstall(folder.FileOf("dl/files"), target, targetIsLeftover: false, Keep(folder, target));

        Assert.Equal("mine", File.ReadAllText(folder.FileOf("kept/1/mine.txt")));
        Assert.True(File.Exists(Path.Combine(target, "bin", "game.exe")));
        Assert.False(Directory.Exists(folder.FileOf("dl/files")));
    }

    [Fact]
    public void WithNeitherTheStagedTreeNorTheTargetThereTheInstallFails()
    {
        using var folder = new TemporaryFolder();

        Assert.Throws<DirectoryNotFoundException>(() =>
            InstallCommit.MoveInstall(folder.FileOf("dl/files"), folder.FileOf("common/Game"), targetIsLeftover: false, Keep(folder, folder.FileOf("common/Game"))));
    }

    [Fact]
    public void ALeftoverWithALinkedFolderLeavesWhatTheLinkPointsToAlone()
    {
        using var folder = new TemporaryFolder();
        using var outside = new TemporaryFolder();
        File.WriteAllText(outside.FileOf("precious.txt"), "keep");
        Stage(folder, Game());
        var target = folder.FileOf("library/steamapps/common/Game");
        Directory.CreateDirectory(target);
        if (!LinkSupport.TryCreateFolderLink(Path.Combine(target, "linked"), outside.Path))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        InstallCommit.MoveInstall(folder.FileOf("dl/files"), target, targetIsLeftover: true, Keep(folder, target));

        Assert.Equal("keep", File.ReadAllText(outside.FileOf("precious.txt")));
        Assert.False(Directory.Exists(Path.Combine(target, "linked")));
    }

    // An installed title, the files of the update, and what the user has put in the folder.
    private sealed class Update : IDisposable
    {
        private readonly TemporaryFolder _folder = new();

        public Update(Func<SyntheticDepot, SyntheticDepot>? shape = null)
        {
            Old = new SyntheticDepot(manifestId: 1)
                .AddFile("bin\\game.exe", 3000, seed: 1)
                .AddFile("bin\\Level.DAT", 2000, seed: 2)
                .AddFile("data\\same.pak", 4000, seed: 3)
                .AddFile("data\\removed.pak", 500, seed: 4)
                .AddFile("old\\deep\\gone.txt", 50, seed: 5)
                .AddFile("config.ini", 100, seed: 6, userConfig: true)
                .AddFolder("emptyold");
            Current = new SyntheticDepot(manifestId: 2)
                .AddFile("bin\\game.exe", 3500, seed: 11)
                .AddFile("BIN\\level.dat", 2100, seed: 12)
                .AddFile("data\\same.pak", 4000, seed: 3)
                .AddFile("data\\new.pak", 800, seed: 13)
                .AddFile("config.ini", 120, seed: 14, userConfig: true)
                .AddFolder("newempty");
            if (shape is not null)
            {
                Current = shape(Current);
            }

            Target = _folder.FileOf("common/Game");
            Old.WriteTo(Target);
            Directory.CreateDirectory(Path.Combine(Target, "saves"));
            File.WriteAllText(Path.Combine(Target, "saves", "slot1.sav"), "save");
            File.WriteAllText(Path.Combine(Target, "config.ini"), "edited by the user");

            Plan = UpdatePlan(Target, [Old], Current);
            using var staged = new DownloadFolder(new PhysicalFileSystem(), _folder.FileOf("dl")).OpenStaging(Plan);
            var installed = new InstalledContent(Plan, Target);
            foreach (var chunk in Plan.Chunks)
            {
                staged.WriteChunk(chunk.Index, installed.TryReadChunk(chunk, out var bytes) ? bytes : ContentOf(chunk, Current));
            }
        }

        public SyntheticDepot Old { get; }

        public SyntheticDepot Current { get; private set; }

        public InstallPlan Plan { get; }

        public string Target { get; }

        public string Staged => _folder.FileOf("dl/files");

        public void Apply() => InstallCommit.ApplyUpdate(Staged, Target, Plan.Deletions, Plan.IsInstalledFile, new KeepAside(_folder.FileOf("kept"), Target, null));

        public string Snapshot() =>
            string.Join(
                "|",
                ReadTree(Target).Select(static pair => pair.Key + "=" + Convert.ToHexString(SHA256.HashData(pair.Value))))
            + "#" + string.Join(",", FoldersOf(Target));

        public void Dispose() => _folder.Dispose();
    }

    [Fact]
    public void AnUpdateReplacesDeletesAndKeepsWhatItShould()
    {
        using var update = new Update();

        update.Apply();

        var tree = ReadTree(update.Target);
        Assert.Equal(
            ["bin/Level.DAT", "bin/game.exe", "config.ini", "data/new.pak", "data/same.pak", "saves/slot1.sav"],
            tree.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(update.Current.ContentOf("bin\\game.exe"), tree["bin/game.exe"]);
        Assert.Equal(update.Current.ContentOf("BIN\\level.dat"), tree["bin/Level.DAT"]);
        Assert.Equal(update.Old.ContentOf("data\\same.pak"), tree["data/same.pak"]);
        Assert.Equal("edited by the user", System.Text.Encoding.UTF8.GetString(tree["config.ini"]));
        Assert.Equal("save", System.Text.Encoding.UTF8.GetString(tree["saves/slot1.sav"]));
        Assert.Equal(["bin", "data", "newempty", "saves"], FoldersOf(update.Target));
        Assert.False(Directory.Exists(update.Staged));
    }

    [Fact]
    public void ARepeatedUpdateChangesNothing()
    {
        using var update = new Update();
        update.Apply();
        var once = update.Snapshot();

        update.Apply();
        update.Apply();

        Assert.Equal(once, update.Snapshot());
    }

    [Fact]
    public void TheUpdatePlanHoldsOnlyTheChangedAndNewFiles()
    {
        using var update = new Update();

        Assert.Equal(["bin/game.exe", "bin/Level.DAT", "data/new.pak"], update.Plan.Files.Select(static f => f.Path));
    }

    // The update stopped after its deletions and after some of its moves.
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AnUpdateThatStoppedAfterAnyNumberOfMovesIsFinishedByTheNextRun(int moved)
    {
        string expected;
        using (var reference = new Update())
        {
            reference.Apply();
            expected = reference.Snapshot();
        }

        using var update = new Update();
        if (moved >= 0)
        {
            foreach (var path in update.Plan.Deletions.Files)
            {
                File.Delete(InstallPath.Combine(update.Target, path));
            }

            foreach (var path in update.Plan.Files.Take(moved).Select(static f => f.Path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(InstallPath.Combine(update.Target, path))!);
                File.Move(InstallPath.Combine(update.Staged, path), InstallPath.Combine(update.Target, path), overwrite: true);
            }
        }

        update.Apply();

        Assert.Equal(expected, update.Snapshot());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AnUpdateThatStoppedAfterSomeDeletionsIsFinishedByTheNextRun(int deleted)
    {
        string expected;
        using (var reference = new Update())
        {
            reference.Apply();
            expected = reference.Snapshot();
        }

        using var update = new Update();
        foreach (var path in update.Plan.Deletions.Files.Take(deleted))
        {
            File.Delete(InstallPath.Combine(update.Target, path));
        }

        update.Apply();

        Assert.Equal(expected, update.Snapshot());
    }

    [Fact]
    public void AnUpdateThatStoppedAfterAllMovesAndFolderDeletionsOnlyNeedsTheStagedFolderGone()
    {
        string expected;
        using (var reference = new Update())
        {
            reference.Apply();
            expected = reference.Snapshot();
        }

        using var update = new Update();
        update.Apply();
        Directory.CreateDirectory(Path.Combine(update.Staged, "bin"));
        Directory.CreateDirectory(Path.Combine(update.Staged, "newempty"));

        update.Apply();

        Assert.Equal(expected, update.Snapshot());
        Assert.False(Directory.Exists(update.Staged));
    }

    [Fact]
    public void AFolderWithTheUsersFilesInItIsNotDeletedWithTheEmptyOnes()
    {
        using var update = new Update();
        File.WriteAllText(Path.Combine(update.Target, "old", "deep", "notes.txt"), "mine");

        update.Apply();

        Assert.True(File.Exists(Path.Combine(update.Target, "old", "deep", "notes.txt")));
        Assert.False(Directory.Exists(Path.Combine(update.Target, "emptyold")));
    }

    [Fact]
    public void AFileOfTheGameInAnotherLetterCaseIsReplacedAndNotDoubled()
    {
        using var update = new Update();

        update.Apply();

        var levels = Directory.GetFiles(Path.Combine(update.Target, "bin")).Select(Path.GetFileName).ToList();
        Assert.Equal(["Level.DAT", "game.exe"], levels.Order(StringComparer.Ordinal).ToList());
    }

    [Fact]
    public void AFileThatBecomesAFolderAndAFolderThatBecomesAFileAreSwapped()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("one", 10, seed: 1).AddFile("two\\x.bin", 10, seed: 2);
        var current = new SyntheticDepot(manifestId: 2).AddFile("one\\y.bin", 10, seed: 3).AddFile("two", 10, seed: 4);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        var plan = UpdatePlan(target, [old], current);
        using (var staged = new DownloadFolder(new PhysicalFileSystem(), folder.FileOf("dl")).OpenStaging(plan))
        {
            WriteAll(staged, plan, current);
        }

        InstallCommit.ApplyUpdate(folder.FileOf("dl/files"), target, plan.Deletions, plan.IsInstalledFile, Keep(folder, target));

        Assert.Equal(["one/y.bin", "two"], ReadTree(target).Keys);
    }

    [Fact]
    public void ALinkedFolderInTheWayOfANewFileIsReplacedAndWhatItPointsToIsNotTouched()
    {
        using var update = new Update();
        using var outside = new TemporaryFolder();
        File.WriteAllText(outside.FileOf("precious.txt"), "keep");
        Directory.Move(Path.Combine(update.Target, "data"), outside.FileOf("data"));
        if (!LinkSupport.TryCreateFolderLink(Path.Combine(update.Target, "data"), outside.FileOf("data")))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        update.Apply();

        Assert.Equal("keep", File.ReadAllText(outside.FileOf("precious.txt")));
        Assert.True(File.Exists(outside.FileOf("data/same.pak")));
        Assert.False(File.Exists(outside.FileOf("data/new.pak")));
        Assert.True(File.Exists(Path.Combine(update.Target, "data", "new.pak")));
        Assert.False(SafeTree.IsLink(Path.Combine(update.Target, "data")));
    }

    [Fact]
    public void ADeletionThatRunsThroughALinkedFolderLeavesItsTargetAlone()
    {
        using var update = new Update();
        using var outside = new TemporaryFolder();
        Directory.Move(Path.Combine(update.Target, "old"), outside.FileOf("old"));
        if (!LinkSupport.TryCreateFolderLink(Path.Combine(update.Target, "old"), outside.FileOf("old")))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        update.Apply();

        Assert.True(File.Exists(outside.FileOf("old/deep/gone.txt")));
        Assert.True(Directory.Exists(outside.FileOf("old/deep")));
    }

    [Fact]
    public void ManifestsMoveToTheInstalledFolderAndTheOldOnesGoLast()
    {
        using var folder = new TemporaryFolder();
        var download = new DownloadFolder(new PhysicalFileSystem(), folder.FileOf("dl"));
        var installed = folder.FileOf("lib/.paneport/steam-1");
        Directory.CreateDirectory(installed);
        File.WriteAllText(Path.Combine(installed, "5-1.manifest"), "old");
        File.WriteAllText(Path.Combine(installed, "6-1.manifest"), "kept by name");
        File.WriteAllText(Path.Combine(installed, "notes.txt"), "not a manifest");
        var five = new DepotVersion(1, 5, 2);
        var six = new DepotVersion(1, 6, 1);
        Directory.CreateDirectory(download.Path);
        File.WriteAllText(download.ManifestPathOf(five), "new five");
        File.WriteAllText(download.ManifestPathOf(six), "new six");

        InstallCommit.ReplaceManifests(download, installed, [five, six]);

        Assert.Equal(["5-2.manifest", "6-1.manifest", "notes.txt"], Directory.GetFiles(installed).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("new six", File.ReadAllText(Path.Combine(installed, "6-1.manifest")));
        Assert.False(File.Exists(download.ManifestPathOf(five)));
    }

    [Fact]
    public void ReplacingManifestsAgainAfterAStopFinishesTheJob()
    {
        using var folder = new TemporaryFolder();
        var download = new DownloadFolder(new PhysicalFileSystem(), folder.FileOf("dl"));
        var installed = folder.FileOf("lib/.paneport/steam-1");
        Directory.CreateDirectory(installed);
        File.WriteAllText(Path.Combine(installed, "5-1.manifest"), "old");
        var five = new DepotVersion(1, 5, 2);
        var six = new DepotVersion(1, 6, 1);
        Directory.CreateDirectory(download.Path);
        File.WriteAllText(download.ManifestPathOf(six), "six");

        // The first run moved five and stopped before it moved six.
        File.WriteAllText(Path.Combine(installed, "5-2.manifest"), "five");
        InstallCommit.ReplaceManifests(download, installed, [five, six]);
        InstallCommit.ReplaceManifests(download, installed, [five, six]);

        Assert.Equal(["5-2.manifest", "6-1.manifest"], Directory.GetFiles(installed).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AManifestThatIsNowhereFailsAndTheOldOnesStay()
    {
        using var folder = new TemporaryFolder();
        var download = new DownloadFolder(new PhysicalFileSystem(), folder.FileOf("dl"));
        var installed = folder.FileOf("lib/.paneport/steam-1");
        Directory.CreateDirectory(installed);
        File.WriteAllText(Path.Combine(installed, "5-1.manifest"), "old");

        Assert.Throws<FileNotFoundException>(() => InstallCommit.ReplaceManifests(download, installed, [new DepotVersion(1, 5, 2)]));

        Assert.True(File.Exists(Path.Combine(installed, "5-1.manifest")));
    }

    [Fact]
    public void ADeletionWithAnUnsafePathIsRefused()
    {
        using var folder = new TemporaryFolder();
        var deletions = new PlanDeletions(["../outside.txt"], []);

        Assert.Throws<ArgumentException>(() => InstallCommit.ApplyUpdate(folder.FileOf("none"), folder.FileOf("target"), deletions, isInstalled: null, Keep(folder, folder.FileOf("target"))));
    }

    [Fact]
    public void ReadOnlyFilesAreReplacedAndDeleted()
    {
        using var update = new Update();
        File.SetAttributes(Path.Combine(update.Target, "bin", "game.exe"), FileAttributes.ReadOnly);
        File.SetAttributes(Path.Combine(update.Target, "data", "removed.pak"), FileAttributes.ReadOnly);

        update.Apply();

        Assert.Equal(update.Current.ContentOf("bin\\game.exe"), File.ReadAllBytes(Path.Combine(update.Target, "bin", "game.exe")));
        Assert.False(File.Exists(Path.Combine(update.Target, "data", "removed.pak")));
    }
}
