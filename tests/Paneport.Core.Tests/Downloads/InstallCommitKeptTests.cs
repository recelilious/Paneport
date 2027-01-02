// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;

namespace Paneport.Core.Tests.Downloads;

// S7.1.3 and S7.1.6: nothing that Paneport did not put in a title's place is deleted by an install
// or an update; it is moved aside (section 11), and a stop at any point can be finished.
public sealed class InstallCommitKeptTests
{
    private static InstallPlan Stage(TemporaryFolder folder, string target, SyntheticDepot old, SyntheticDepot current)
    {
        var plan = UpdatePlan(target, [old], current);
        using var staged = new DownloadFolder(new PhysicalFileSystem(), folder.FileOf("dl")).OpenStaging(plan);
        WriteAll(staged, plan, current);
        return plan;
    }

    private static string Staged(TemporaryFolder folder) => folder.FileOf("dl/files");

    private static KeepAside Keep(TemporaryFolder folder, string titleFolder) => new(folder.FileOf("kept"), titleFolder, null);

    [Fact]
    public void AFolderWithAnEmptySubfolderThatBecomesAFileIsReplacedAndNothingIsKept()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("two\\sub\\x.bin", 10, seed: 2).AddFolder("two\\sub");
        var current = new SyntheticDepot(manifestId: 2).AddFile("two", 10, seed: 4);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        var plan = Stage(folder, target, old, current);

        InstallCommit.ApplyUpdate(Staged(folder), target, plan.Deletions, plan.IsInstalledFile, Keep(folder, target));

        Assert.Equal(["two"], ReadTree(target).Keys);
        Assert.Equal(current.ContentOf("two"), File.ReadAllBytes(Path.Combine(target, "two")));
        Assert.False(Directory.Exists(folder.FileOf("kept")));
    }

    [Fact]
    public void AFolderThatBecomesAFileAndHoldsAUsersFileIsMovedAsideAndTheUpdateFinishes()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("two\\x.bin", 10, seed: 2);
        var current = new SyntheticDepot(manifestId: 2).AddFile("two", 10, seed: 4);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        Directory.CreateDirectory(Path.Combine(target, "two", "saves"));
        File.WriteAllText(Path.Combine(target, "two", "saves", "slot.sav"), "mine");
        var plan = Stage(folder, target, old, current);
        var keep = Keep(folder, target);

        InstallCommit.ApplyUpdate(Staged(folder), target, plan.Deletions, plan.IsInstalledFile, keep);
        var after = ReadTree(target);
        InstallCommit.ApplyUpdate(Staged(folder), target, plan.Deletions, plan.IsInstalledFile, keep);

        Assert.Equal(["two"], after.Keys);
        Assert.Equal("mine", File.ReadAllText(folder.FileOf("kept/1/two/saves/slot.sav")));
        AssertSameTree(after, ReadTree(target));
    }

    [Fact]
    public void AnUpdateThatStoppedAfterTheDeletionsAndInTheMiddleOfAKeptFolderIsFinished()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("two\\sub\\x.bin", 10, seed: 2).AddFolder("two\\sub");
        var current = new SyntheticDepot(manifestId: 2).AddFile("two", 10, seed: 4);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        File.WriteAllText(Path.Combine(target, "two", "sub", "mine.txt"), "mine");
        var plan = Stage(folder, target, old, current);
        File.Delete(Path.Combine(target, "two", "sub", "x.bin"));

        InstallCommit.ApplyUpdate(Staged(folder), target, plan.Deletions, plan.IsInstalledFile, Keep(folder, target));

        Assert.Equal(["two"], ReadTree(target).Keys);
        Assert.Equal("mine", File.ReadAllText(folder.FileOf("kept/1/two/sub/mine.txt")));
    }

    // D1: a file of the user, or one that the game made, stands where the new version adds a file. A
    // program file that the old version had is Paneport's, also when somebody changed it.
    [Fact]
    public void AFileThatTheOldVersionDidNotHaveIsMovedAsideForTheNewFileOfItsName()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("bin\\game.exe", 10, seed: 2);
        var current = new SyntheticDepot(manifestId: 2).AddFile("bin\\game.exe", 12, seed: 3).AddFile("bin\\mods.cfg", 10, seed: 4);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        File.WriteAllText(Path.Combine(target, "bin", "mods.cfg"), "mine");
        File.WriteAllText(Path.Combine(target, "bin", "game.exe"), "patched");
        var plan = Stage(folder, target, old, current);
        var keep = Keep(folder, target);

        InstallCommit.ApplyUpdate(Staged(folder), target, plan.Deletions, plan.IsInstalledFile, keep);
        InstallCommit.ApplyUpdate(Staged(folder), target, plan.Deletions, plan.IsInstalledFile, keep);

        Assert.Equal(current.ContentOf("bin\\mods.cfg"), File.ReadAllBytes(Path.Combine(target, "bin", "mods.cfg")));
        Assert.Equal(current.ContentOf("bin\\game.exe"), File.ReadAllBytes(Path.Combine(target, "bin", "game.exe")));
        Assert.Equal(["1/bin/mods.cfg"], ReadTree(folder.FileOf("kept")).Keys);
        Assert.Equal("mine", File.ReadAllText(folder.FileOf("kept/1/bin/mods.cfg")));
    }

    // Applies the update with what the old manifests say, as the commit does.
    private static void Apply(TemporaryFolder folder, string target, SyntheticDepot old, InstallPlan plan) =>
        InstallCommit.ApplyUpdate(
            Staged(folder),
            target,
            plan.Deletions,
            plan.IsInstalledFile,
            Keep(folder, target),
            InstallCommit.ChangedSince(target, [old.Manifest()]));

    [Fact]
    public void AChangedFileStaysWhenTheNewVersionDropsItAndIsKeptWhenItChangesIt()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("save\\dropped.dat", 300, seed: 1).AddFile("save\\changed.dat", 300, seed: 2);
        var current = new SyntheticDepot(manifestId: 2).AddFile("save\\changed.dat", 300, seed: 3);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        File.WriteAllText(Path.Combine(target, "save", "dropped.dat"), "mine");
        File.WriteAllText(Path.Combine(target, "save", "changed.dat"), "forty hours");
        var plan = Stage(folder, target, old, current);

        Apply(folder, target, old, plan);
        Apply(folder, target, old, plan);

        Assert.Equal("mine", File.ReadAllText(Path.Combine(target, "save", "dropped.dat")));
        Assert.Equal(current.ContentOf("save\\changed.dat"), File.ReadAllBytes(Path.Combine(target, "save", "changed.dat")));
        Assert.Equal(["1/save/changed.dat"], ReadTree(folder.FileOf("kept")).Keys);
        Assert.Equal("forty hours", File.ReadAllText(folder.FileOf("kept/1/save/changed.dat")));
    }

    [Fact]
    public void UntouchedFilesAreReplacedAndDeletedAndNothingIsKept()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("dropped.dat", 300, seed: 1).AddFile("changed.dat", 300, seed: 2);
        var current = new SyntheticDepot(manifestId: 2).AddFile("changed.dat", 300, seed: 3);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        var plan = Stage(folder, target, old, current);

        Apply(folder, target, old, plan);

        Assert.Equal(["changed.dat"], ReadTree(target).Keys);
        Assert.False(Directory.Exists(folder.FileOf("kept")));
    }

    [Theory]
    [InlineData("bin\\game.exe")]
    [InlineData("bin\\engine.DLL")]
    [InlineData("bin\\driver.sys")]
    [InlineData("steam_appid.txt")]
    public void AChangedProgramFileAndTheAppIdFileAreAlwaysReplacedAndDeleted(string name)
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile(name, 300, seed: 1).AddFile("gone\\" + name, 300, seed: 2);
        var current = new SyntheticDepot(manifestId: 2).AddFile(name, 300, seed: 3);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        File.WriteAllText(InstallPath.Combine(target, name.Replace('\\', '/')), "patched");
        File.WriteAllText(InstallPath.Combine(target, "gone/" + name.Replace('\\', '/')), "patched");
        var plan = Stage(folder, target, old, current);

        Apply(folder, target, old, plan);

        Assert.Equal([name.Replace('\\', '/')], ReadTree(target).Keys);
        Assert.False(Directory.Exists(folder.FileOf("kept")));
    }

    [Fact]
    public void ADroppedFileThatHoldsAProgramUnderAnotherNameIsDeleted()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("plugin.asi", 300, seed: 1);
        var current = new SyntheticDepot(manifestId: 2).AddFile("other.bin", 10, seed: 2);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        var image = new byte[128];
        "MZ"u8.CopyTo(image);
        image[0x3C] = 64;
        "PE"u8.CopyTo(image.AsSpan(64));
        File.WriteAllBytes(Path.Combine(target, "plugin.asi"), image);
        var plan = Stage(folder, target, old, current);

        Apply(folder, target, old, plan);

        Assert.Equal(["other.bin"], ReadTree(target).Keys);
    }

    [Fact]
    public void TwoFilesOfOneNameAreKeptWithTheFoldersThatTheyWereIn()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("one\\save.dat", 300, seed: 1).AddFile("two\\save.dat", 300, seed: 2);
        var current = new SyntheticDepot(manifestId: 2).AddFile("one\\save.dat", 300, seed: 3).AddFile("two\\save.dat", 300, seed: 4);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        File.WriteAllText(Path.Combine(target, "one", "save.dat"), "first");
        File.WriteAllText(Path.Combine(target, "two", "save.dat"), "second");
        var plan = Stage(folder, target, old, current);

        Apply(folder, target, old, plan);

        // Which of the two gets which number depends on the order of the disk.
        var kept = ReadTree(folder.FileOf("kept"))
            .Select(static pair => pair.Key[(pair.Key.IndexOf('/', StringComparison.Ordinal) + 1)..] + "=" + System.Text.Encoding.UTF8.GetString(pair.Value));
        Assert.Equal(["one/save.dat=first", "two/save.dat=second"], kept.Order(StringComparer.Ordinal));
    }

    // A game may let a small file that it came with grow past the limit of the comparison.
    [Fact]
    public void AFileThatGrewOverTheLimitIsLeftAndKept()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("dropped.dat", 300, seed: 1).AddFile("changed.dat", 300, seed: 2);
        var current = new SyntheticDepot(manifestId: 2).AddFile("changed.dat", 400, seed: 3);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        var grown = new byte[(1024 * 1024) + 1];
        File.WriteAllBytes(Path.Combine(target, "dropped.dat"), grown);
        File.WriteAllBytes(Path.Combine(target, "changed.dat"), grown);
        var plan = Stage(folder, target, old, current);

        Apply(folder, target, old, plan);

        Assert.Equal(grown, File.ReadAllBytes(Path.Combine(target, "dropped.dat")));
        Assert.Equal(["1/changed.dat"], ReadTree(folder.FileOf("kept")).Keys);
        Assert.Equal(grown, File.ReadAllBytes(folder.FileOf("kept/1/changed.dat")));
    }

    // The limit holds for what the manifest gives.
    [Fact]
    public void AChangedFileThatTheManifestGivesAsOverTheLimitIsReplacedAndDeleted()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("dropped.dat", (1024 * 1024) + 1, seed: 1).AddFile("changed.dat", (1024 * 1024) + 1, seed: 2);
        var current = new SyntheticDepot(manifestId: 2).AddFile("changed.dat", 400, seed: 3);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        File.WriteAllBytes(Path.Combine(target, "dropped.dat"), new byte[300]);
        File.WriteAllBytes(Path.Combine(target, "changed.dat"), new byte[300]);
        var plan = Stage(folder, target, old, current);

        Apply(folder, target, old, plan);

        Assert.Equal(["changed.dat"], ReadTree(target).Keys);
        Assert.False(Directory.Exists(folder.FileOf("kept")));
    }

    // A file that was left as the player's gives way to a folder of its name, and the other way round.
    [Fact]
    public void AChangedFileWhosePathTheNewVersionNeedsIsMovedAside()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("one", 10, seed: 1).AddFile("two\\x.bin", 10, seed: 2);
        var current = new SyntheticDepot(manifestId: 2).AddFile("one\\y.bin", 10, seed: 3).AddFile("two", 10, seed: 4);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        File.WriteAllText(Path.Combine(target, "one"), "mine");
        File.WriteAllText(Path.Combine(target, "two", "x.bin"), "also mine");
        var plan = Stage(folder, target, old, current);

        Apply(folder, target, old, plan);
        Apply(folder, target, old, plan);

        Assert.Equal(["one/y.bin", "two"], ReadTree(target).Keys);
        Assert.Equal(["also mine", "mine"], ReadTree(folder.FileOf("kept")).Values.Select(System.Text.Encoding.UTF8.GetString).Order(StringComparer.Ordinal));
    }

    // The commit was cut short after it had replaced one file and put another aside, with that one's
    // new file still to move. What was replaced is Steam's and differs from the old manifest.
    [Fact]
    public void AnUpdateThatStoppedAfterAReplacementKeepsNothingOfSteamsWhenItRunsAgain()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("a.dat", 300, seed: 1).AddFile("b.dat", 300, seed: 2);
        var current = new SyntheticDepot(manifestId: 2).AddFile("a.dat", 300, seed: 3).AddFile("b.dat", 300, seed: 4);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        File.WriteAllText(Path.Combine(target, "b.dat"), "mine");
        var plan = Stage(folder, target, old, current);
        File.Move(Path.Combine(Staged(folder), "a.dat"), Path.Combine(target, "a.dat"), overwrite: true);
        Keep(folder, target).Move(Path.Combine(target, "b.dat"));

        Apply(folder, target, old, plan);

        Assert.Equal(current.ContentOf("a.dat"), File.ReadAllBytes(Path.Combine(target, "a.dat")));
        Assert.Equal(current.ContentOf("b.dat"), File.ReadAllBytes(Path.Combine(target, "b.dat")));
        Assert.Equal(["1/b.dat"], ReadTree(folder.FileOf("kept")).Keys);
        Assert.Equal("mine", File.ReadAllText(folder.FileOf("kept/1/b.dat")));
    }

    [Fact]
    public void AFileWithTheBytesOfTheNewOneIsNotKeptTwice()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("a.bin", 10, seed: 2);
        var current = new SyntheticDepot(manifestId: 2).AddFile("a.bin", 10, seed: 2).AddFile("new.pak", 300_000, seed: 4).AddFile("other.pak", 300_000, seed: 5);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        File.WriteAllBytes(Path.Combine(target, "new.pak"), current.ContentOf("new.pak"));
        var changed = current.ContentOf("other.pak").ToArray();
        changed[^1] ^= 1;
        File.WriteAllBytes(Path.Combine(target, "other.pak"), changed);
        var plan = Stage(folder, target, old, current);

        InstallCommit.ApplyUpdate(Staged(folder), target, plan.Deletions, plan.IsInstalledFile, Keep(folder, target));

        Assert.Equal(["1/other.pak"], ReadTree(folder.FileOf("kept")).Keys);
        Assert.Equal(current.ContentOf("other.pak"), File.ReadAllBytes(Path.Combine(target, "other.pak")));
    }

    [Fact]
    public void AFileOfTheUserInTheWayOfANewFolderIsMovedAside()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("other.bin", 10, seed: 2);
        var current = new SyntheticDepot(manifestId: 2).AddFile("other.bin", 10, seed: 2).AddFile("data\\y.bin", 10, seed: 3);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        File.WriteAllText(Path.Combine(target, "data"), "mine");
        var plan = Stage(folder, target, old, current);

        InstallCommit.ApplyUpdate(Staged(folder), target, plan.Deletions, plan.IsInstalledFile, Keep(folder, target));

        Assert.Equal(current.ContentOf("data\\y.bin"), File.ReadAllBytes(Path.Combine(target, "data", "y.bin")));
        Assert.Equal("mine", File.ReadAllText(folder.FileOf("kept/1/data")));
    }

    [Fact]
    public void ThingsThatAreMovedAsideGetTheNextFreeNumber()
    {
        using var folder = new TemporaryFolder();
        var keep = Keep(folder, folder.Path);
        foreach (var name in new[] { "a", "b", "c" })
        {
            File.WriteAllText(folder.FileOf("same"), name);
            keep.Move(folder.FileOf("same"));
        }

        Assert.Equal("a", File.ReadAllText(folder.FileOf("kept/1/same")));
        Assert.Equal("c", File.ReadAllText(folder.FileOf("kept/3/same")));
        Assert.False(File.Exists(folder.FileOf("same")));
    }

    [Fact]
    public void ANumberThatIsTakenIsSkipped()
    {
        using var folder = new TemporaryFolder();
        Directory.CreateDirectory(folder.FileOf("kept/1"));
        Directory.CreateDirectory(folder.FileOf("kept/2"));
        File.WriteAllText(folder.FileOf("x"), "x");

        var place = Keep(folder, folder.Path).Move(folder.FileOf("x"));

        Assert.Equal(Path.Combine(folder.Path, "kept", "3", "x"), place);
    }

    [Fact]
    public void MovingSomethingAsideWritesOneLineThatNamesNoPath()
    {
        using var folder = new TemporaryFolder();
        var log = new RecordingLog();
        File.WriteAllText(folder.FileOf("secret-name.txt"), "x");

        new KeepAside(folder.FileOf("kept"), folder.Path, log).Move(folder.FileOf("secret-name.txt"));

        var line = Assert.Single(log.Lines);
        Assert.DoesNotContain("secret-name", line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(folder.Path, line.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFolderThatIsMovedAsideKeepsAllItHolds()
    {
        using var folder = new TemporaryFolder();
        Directory.CreateDirectory(folder.FileOf("game/deep"));
        File.WriteAllText(folder.FileOf("game/deep/s.sav"), "save");

        Keep(folder, folder.Path).Move(folder.FileOf("game"));

        Assert.Equal("save", File.ReadAllText(folder.FileOf("kept/1/game/deep/s.sav")));
        Assert.False(Directory.Exists(folder.FileOf("game")));
    }

    [Fact]
    public void TheTitlesFolderThatIsMovedAsideBecomesTheNumberedFolder()
    {
        using var folder = new TemporaryFolder();
        Directory.CreateDirectory(folder.FileOf("game/deep"));
        File.WriteAllText(folder.FileOf("game/deep/s.sav"), "save");

        Keep(folder, folder.FileOf("game")).Move(folder.FileOf("game"));

        Assert.Equal(["1/deep/s.sav"], ReadTree(folder.FileOf("kept")).Keys);
        Assert.False(Directory.Exists(folder.FileOf("game")));
    }

    [Fact]
    public void AFileWhereTheTitlesFolderGoesKeepsItsName()
    {
        using var folder = new TemporaryFolder();
        File.WriteAllText(folder.FileOf("game"), "mine");

        Keep(folder, folder.FileOf("game")).Move(folder.FileOf("game"));

        Assert.Equal("mine", File.ReadAllText(folder.FileOf("kept/1/game")));
        Assert.False(File.Exists(folder.FileOf("game")));
    }
}
