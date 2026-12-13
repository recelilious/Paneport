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

    [Fact]
    public void AFolderWithAnEmptySubfolderThatBecomesAFileIsReplacedAndNothingIsKept()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddFile("two\\sub\\x.bin", 10, seed: 2).AddFolder("two\\sub");
        var current = new SyntheticDepot(manifestId: 2).AddFile("two", 10, seed: 4);
        var target = folder.FileOf("common/Game");
        old.WriteTo(target);
        var plan = Stage(folder, target, old, current);

        InstallCommit.ApplyUpdate(Staged(folder), target, plan.Deletions, plan.IsInstalledFile, new KeepAside(folder.FileOf("kept"), null));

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
        var keep = new KeepAside(folder.FileOf("kept"), null);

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

        InstallCommit.ApplyUpdate(Staged(folder), target, plan.Deletions, plan.IsInstalledFile, new KeepAside(folder.FileOf("kept"), null));

        Assert.Equal(["two"], ReadTree(target).Keys);
        Assert.Equal("mine", File.ReadAllText(folder.FileOf("kept/1/two/sub/mine.txt")));
    }

    // D1: a file of the user, or one that the game made, stands where the new version adds a file. A
    // file that the old version had is Paneport's, also when somebody changed it.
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
        var keep = new KeepAside(folder.FileOf("kept"), null);

        InstallCommit.ApplyUpdate(Staged(folder), target, plan.Deletions, plan.IsInstalledFile, keep);
        InstallCommit.ApplyUpdate(Staged(folder), target, plan.Deletions, plan.IsInstalledFile, keep);

        Assert.Equal(current.ContentOf("bin\\mods.cfg"), File.ReadAllBytes(Path.Combine(target, "bin", "mods.cfg")));
        Assert.Equal(current.ContentOf("bin\\game.exe"), File.ReadAllBytes(Path.Combine(target, "bin", "game.exe")));
        Assert.Equal(["1/mods.cfg"], ReadTree(folder.FileOf("kept")).Keys);
        Assert.Equal("mine", File.ReadAllText(folder.FileOf("kept/1/mods.cfg")));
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

        InstallCommit.ApplyUpdate(Staged(folder), target, plan.Deletions, plan.IsInstalledFile, new KeepAside(folder.FileOf("kept"), null));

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

        InstallCommit.ApplyUpdate(Staged(folder), target, plan.Deletions, plan.IsInstalledFile, new KeepAside(folder.FileOf("kept"), null));

        Assert.Equal(current.ContentOf("data\\y.bin"), File.ReadAllBytes(Path.Combine(target, "data", "y.bin")));
        Assert.Equal("mine", File.ReadAllText(folder.FileOf("kept/1/data")));
    }

    [Fact]
    public void ThingsThatAreMovedAsideGetTheNextFreeNumber()
    {
        using var folder = new TemporaryFolder();
        var keep = new KeepAside(folder.FileOf("kept"), null);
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

        var place = new KeepAside(folder.FileOf("kept"), null).Move(folder.FileOf("x"));

        Assert.Equal(Path.Combine(folder.Path, "kept", "3", "x"), place);
    }

    [Fact]
    public void MovingSomethingAsideWritesOneLineThatNamesNoPath()
    {
        using var folder = new TemporaryFolder();
        var log = new RecordingLog();
        File.WriteAllText(folder.FileOf("secret-name.txt"), "x");

        new KeepAside(folder.FileOf("kept"), log).Move(folder.FileOf("secret-name.txt"));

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

        new KeepAside(folder.FileOf("kept"), null).Move(folder.FileOf("game"));

        Assert.Equal("save", File.ReadAllText(folder.FileOf("kept/1/game/deep/s.sav")));
        Assert.False(Directory.Exists(folder.FileOf("game")));
    }
}
