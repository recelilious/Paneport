// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Xunit;

namespace Paneport.Core.Tests.Prefixes;

// S4.4.6: the prefix installer against real temporary folders. Each test ends by comparing the
// whole tree of the prefix with the tree that the case should leave.
public sealed class PrefixInstallerTests
{
    private const string Windows = PrefixWorkspace.Windows;

    private static readonly Dictionary<string, string> s_version1 = new()
    {
        ["drive_c/windows/system32/a.dll"] = "a1",
        ["drive_c/windows/system32/old.dll"] = "old",
        ["drive_c/windows/win.ini"] = "ini1",
        ["drive_c/users/paneport/Desktop/readme.txt"] = "template",
        ["system.reg"] = "system1",
        ["user.reg"] = "user1",
        ["dosdevices/placeholder"] = string.Empty,
    };

    private static readonly Dictionary<string, string> s_version2 = new()
    {
        ["drive_c/windows/system32/a.dll"] = "a2",
        ["drive_c/windows/system32/new.dll"] = "new",
        ["drive_c/windows/win.ini"] = "ini2",
        ["drive_c/users/paneport/Desktop/readme.txt"] = "template2",
        ["system.reg"] = "system2",
        ["user.reg"] = "user2",
        ["dosdevices/placeholder"] = string.Empty,
    };

    [Fact]
    public async Task AFirstInstallCopiesTheTemplateAndMarksThePrefixesFolder()
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeTemplate(1, s_version1, Windows);

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Installed, result.Outcome);
        Assert.Equal(1, result.InstalledVersion);
        Assert.Equal(0, result.MaterializedFiles);
        Assert.Equal(TimeSpan.Zero, result.MaterializeTime);
        Assert.Equal("Library/Application Support/Paneport/prefixes/shared", result.PrefixFolder);
        Assert.Equal(PrefixWorkspace.Tree(workspace.Template), PrefixWorkspace.Tree(workspace.Prefix));
        Assert.Equal([PrefixNames.Shared], Directory.EnumerateDirectories(workspace.PrefixesFolder).Select(Path.GetFileName));
        Assert.Equal(1, Assert.Single(workspace.Marks.Marks).Value);
        Assert.DoesNotContain(workspace.Log.Lines, line => line.Message.Contains(workspace.Container, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(workspace.Log.Lines, line => line.Message.Contains(workspace.Container.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ACurrentInstallIsLeftAloneAndCopiesNothing()
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeTemplate(1, s_version1, Windows);
        await workspace.Install();
        PrefixWorkspace.Write(workspace.Prefix, "drive_c/users/paneport/save.dat", "progress");
        File.WriteAllText(Path.Combine(workspace.Prefix, "user.reg"), "edited");
        var before = PrefixWorkspace.Tree(workspace.Prefix);
        var files = new FlakyPrefixFiles();

        var result = await workspace.Install(files);

        Assert.Equal(PrefixInstallOutcome.AlreadyCurrent, result.Outcome);
        Assert.Equal(0, files.Copies);
        Assert.Equal(0, result.MaterializedFiles);
        Assert.Equal(before, PrefixWorkspace.Tree(workspace.Prefix));
    }

    [Fact]
    public async Task ALeftoverStagingFolderIsDeletedAndTheCopyRestarts()
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeTemplate(1, s_version1, Windows);
        var staging = Path.Combine(workspace.PrefixesFolder, ".staging-shared");
        PrefixWorkspace.Write(staging, "stale/file.txt", "left by an earlier run");
        PrefixWorkspace.Write(staging, "drive_c/windows/system32/a.dll", "partial");

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Installed, result.Outcome);
        Assert.False(Directory.Exists(staging));
        Assert.Equal(PrefixWorkspace.Tree(workspace.Template), PrefixWorkspace.Tree(workspace.Prefix));
    }

    [Fact]
    public async Task ACopyThatStopsHalfWayLeavesNoPrefixAndTheNextRunCompletesIt()
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeTemplate(1, s_version1, Windows);

        var failed = await workspace.Install(new FlakyPrefixFiles(failAfterCopies: 3));

        Assert.Equal(PrefixInstallOutcome.Failed, failed.Outcome);
        Assert.Equal("IOException", failed.FailureReason);
        Assert.False(failed.PrefixExists);
        Assert.False(Directory.Exists(workspace.Prefix));
        var staging = Path.Combine(workspace.PrefixesFolder, ".staging-shared");
        Assert.True(Directory.Exists(staging));
        Assert.False(File.Exists(Path.Combine(staging, TemplateMarker.FileName)));

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Installed, result.Outcome);
        Assert.False(Directory.Exists(staging));
        Assert.Equal(PrefixWorkspace.Tree(workspace.Template), PrefixWorkspace.Tree(workspace.Prefix));
    }

    [Fact]
    public async Task ANewerTemplateReplacesTheNamedFoldersAndKeepsTheRegistryAndTheUsersFiles()
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeTemplate(1, s_version1, Windows);
        await workspace.Install();
        PrefixWorkspace.Write(workspace.Prefix, "drive_c/users/paneport/save.dat", "progress");
        PrefixWorkspace.Write(workspace.Prefix, "drive_c/Program Files/game/game.exe", "game");
        File.WriteAllText(Path.Combine(workspace.Prefix, "user.reg"), "edited user");
        File.WriteAllText(Path.Combine(workspace.Prefix, "system.reg"), "edited system");
        workspace.MakeTemplate(2, s_version2, Windows);

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Updated, result.Outcome);
        Assert.Equal(2, result.InstalledVersion);
        Assert.Equal(
            [
                "dosdevices/",
                "dosdevices/placeholder=",
                "drive_c/",
                "drive_c/Program Files/",
                "drive_c/Program Files/game/",
                "drive_c/Program Files/game/game.exe=game",
                "drive_c/users/",
                "drive_c/users/paneport/",
                "drive_c/users/paneport/Desktop/",
                "drive_c/users/paneport/Desktop/readme.txt=template",
                "drive_c/users/paneport/save.dat=progress",
                "drive_c/windows/",
                "drive_c/windows/system32/",
                "drive_c/windows/system32/a.dll=a2",
                "drive_c/windows/system32/new.dll=new",
                "drive_c/windows/win.ini=ini1",
                "paneport-template.json=" + File.ReadAllText(Path.Combine(workspace.Template, TemplateMarker.FileName)),
                "system.reg=edited system",
                "user.reg=edited user",
            ],
            PrefixWorkspace.Tree(workspace.Prefix));
        Assert.Equal(2, Assert.Single(workspace.Marks.Marks).Value);
    }

    [Fact]
    public async Task AnUpdateThatStopsBeforeTheMarkerIsRewrittenCompletesOnTheNextRun()
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeTemplate(1, s_version1, Windows);
        await workspace.Install();
        PrefixWorkspace.Write(workspace.Prefix, "drive_c/users/paneport/save.dat", "progress");
        workspace.MakeTemplate(2, s_version2, Windows);

        var failed = await workspace.Install(new FlakyPrefixFiles(failAfterCopies: 1));

        Assert.Equal(PrefixInstallOutcome.Failed, failed.Outcome);
        Assert.True(TemplateMarker.TryParse(File.ReadAllBytes(Path.Combine(workspace.Prefix, TemplateMarker.FileName)), out var stillOld, out _));
        Assert.Equal(1, stillOld!.Version);

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Updated, result.Outcome);
        var expected = PrefixWorkspace.Tree(workspace.Template);
        var actual = PrefixWorkspace.Tree(workspace.Prefix);
        static bool replaced(string entry) => entry.StartsWith(Windows, StringComparison.Ordinal) && !entry.Contains("win.ini", StringComparison.Ordinal);
        Assert.Equal(expected.Where(replaced), actual.Where(replaced));
        Assert.Contains("drive_c/windows/win.ini=ini1", actual);
        Assert.Contains("drive_c/users/paneport/save.dat=progress", actual);
        Assert.Contains(expected.Single(entry => entry.StartsWith("paneport-template.json", StringComparison.Ordinal)), actual);
        Assert.DoesNotContain(actual, entry => entry.Contains(".paneport-tmp", StringComparison.Ordinal));
        Assert.DoesNotContain(actual, entry => entry.Contains("old.dll", StringComparison.Ordinal));
    }

    // Games keep settings and scores in the profile files of the Windows folder (WriteProfileString).
    [Theory]
    [InlineData("win.ini")]
    [InlineData("system.ini")]
    [InlineData("OTHER.INI")]
    public async Task AnUpdateKeepsAProfileFileOfTheWindowsFolderThatThePrefixHas(string name)
    {
        using var workspace = new PrefixWorkspace();
        var path = Windows + name;
        workspace.MakeTemplate(1, new Dictionary<string, string>(s_version1) { [path] = "first" }, Windows);
        await workspace.Install();
        PrefixWorkspace.Write(workspace.Prefix, path, "highscore=9000");
        workspace.MakeTemplate(2, new Dictionary<string, string>(s_version2) { [path] = "second" }, Windows);

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Updated, result.Outcome);
        Assert.Contains(path + "=highscore=9000", PrefixWorkspace.Tree(workspace.Prefix));

        // A template without the file does not take it either.
        var version3 = new Dictionary<string, string>(s_version2);
        version3.Remove(path);
        workspace.MakeTemplate(3, version3, Windows);

        await workspace.Install();

        Assert.Contains(path + "=highscore=9000", PrefixWorkspace.Tree(workspace.Prefix));
    }

    [Fact]
    public async Task AnUpdateWritesAMissingProfileFileAndReplacesAnIniFileFurtherDown()
    {
        using var workspace = new PrefixWorkspace();
        var version1 = new Dictionary<string, string>(s_version1) { ["drive_c/windows/inf/setup.ini"] = "first" };
        workspace.MakeTemplate(1, version1, Windows);
        await workspace.Install();
        File.Delete(Path.Combine(workspace.Prefix, "drive_c", "windows", "win.ini"));
        var version2 = new Dictionary<string, string>(s_version2) { ["drive_c/windows/inf/setup.ini"] = "second" };
        workspace.MakeTemplate(2, version2, Windows);

        await workspace.Install();

        var tree = PrefixWorkspace.Tree(workspace.Prefix);
        Assert.Contains("drive_c/windows/win.ini=ini2", tree);
        Assert.Contains("drive_c/windows/inf/setup.ini=second", tree);
        Assert.DoesNotContain(tree, entry => entry.Contains(".paneport-tmp", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnOlderBundledTemplateLeavesThePrefixAloneAndWarns()
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeTemplate(2, s_version2, Windows);
        await workspace.Install();
        var before = PrefixWorkspace.Tree(workspace.Prefix);
        workspace.MakeTemplate(1, s_version1, Windows);

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.TemplateOlder, result.Outcome);
        Assert.Equal(2, result.InstalledVersion);
        Assert.Equal(before, PrefixWorkspace.Tree(workspace.Prefix));
        Assert.Contains(workspace.Log.Lines, line => line.Level == LogLevel.Warning);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APrefixWithoutAValidMarkerIsLeftAloneAndReported(bool unreadableMarker)
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeTemplate(1, s_version1, Windows);
        PrefixWorkspace.Write(workspace.Prefix, "system.reg", "made by hand");
        PrefixWorkspace.Write(workspace.Prefix, "drive_c/windows/win.ini", "mine");
        if (unreadableMarker)
        {
            PrefixWorkspace.Write(workspace.Prefix, TemplateMarker.FileName, "not json");
        }

        var before = PrefixWorkspace.Tree(workspace.Prefix);

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Unmanaged, result.Outcome);
        Assert.Null(result.InstalledVersion);
        Assert.True(result.PrefixExists);
        Assert.Equal(before, PrefixWorkspace.Tree(workspace.Prefix));
        Assert.Contains(workspace.Log.Lines, line => line.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task ABundleWithoutATemplateDoesNothing()
    {
        using var workspace = new PrefixWorkspace();

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.NoTemplate, result.Outcome);
        Assert.False(result.PrefixExists);
        Assert.False(Directory.Exists(workspace.PrefixesFolder));
        Assert.Empty(workspace.Marks.Marks);
    }

    [Fact]
    public async Task ATemplateWithAnInvalidMarkerFailsWithoutCopying()
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeTemplate(1, s_version1, Windows);
        PrefixWorkspace.Write(workspace.Template, TemplateMarker.FileName, "{ \"schema\": 2 }");

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Failed, result.Outcome);
        Assert.False(Directory.Exists(workspace.Prefix));
    }

    [Fact]
    public async Task TwoCallsAtOnceInstallOnceAndTheSecondFindsThePrefixCurrent()
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeTemplate(1, s_version1, Windows);
        var installer = workspace.Installer();

        var first = installer.InstallAsync(PrefixNames.Shared, CancellationToken.None);
        var second = installer.InstallAsync(PrefixNames.Shared, CancellationToken.None);

        var outcomes = (await Task.WhenAll(first, second)).Select(result => result.Outcome).Order().ToList();
        Assert.Equal([PrefixInstallOutcome.Installed, PrefixInstallOutcome.AlreadyCurrent], outcomes.Order().ToList());
        Assert.Equal(PrefixWorkspace.Tree(workspace.Template), PrefixWorkspace.Tree(workspace.Prefix));
    }

    // S4.4.6: files that the marker lists are copied from the bundle's wine folder, not held by the template.
    [Fact]
    public async Task AFirstInstallMaterializesTheListedFilesFromTheBundle()
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeMaterializedTemplate(
            1,
            s_version1,
            new Dictionary<string, string>
            {
                ["drive_c/windows/system32/kernel32.dll"] = "aarch64-windows/kernel32.dll",
                ["drive_c/windows/syswow64/other name.dll"] = "aarch64-windows/ntdll.dll",
            },
            new Dictionary<string, string>
            {
                ["aarch64-windows/kernel32.dll"] = "kernel32 v1",
                ["aarch64-windows/ntdll.dll"] = "ntdll v1",
            },
            Windows);
        var files = new FlakyPrefixFiles();

        var result = await workspace.Install(files);

        Assert.Equal(PrefixInstallOutcome.Installed, result.Outcome);
        Assert.Equal(2, files.Clones);
        Assert.Equal(2, result.MaterializedFiles);
        Assert.True(result.MaterializeTime >= TimeSpan.Zero);
        var tree = PrefixWorkspace.Tree(workspace.Prefix);
        Assert.Contains("drive_c/windows/system32/kernel32.dll=kernel32 v1", tree);
        Assert.Contains("drive_c/windows/syswow64/other name.dll=ntdll v1", tree);
        Assert.Contains("drive_c/windows/system32/a.dll=a1", tree);
        Assert.Contains(workspace.Log.Lines, line => line.Message.StartsWith("Materialized 2 files", StringComparison.Ordinal));
        Assert.DoesNotContain(workspace.Log.Lines, line => line.Message.Contains(workspace.Container, StringComparison.OrdinalIgnoreCase));
    }

    // Whether the copies of the Windows files are clones on the phone shows only in the free space.
    [Theory]
    [InlineData(3000L, 2300L, " The free space went from 3000 to 2300 MiB.")]
    [InlineData(3000L, 3001L, " The free space went from 3000 to 3001 MiB.")]
    [InlineData(null, 2300L, "")]
    [InlineData(3000L, null, "")]
    public async Task TheLogSaysWhatTheFilesFromTheBundleTookOfTheFreeSpace(long? before, long? after, string expected)
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeMaterializedTemplate(
            1,
            s_version1,
            new Dictionary<string, string> { ["drive_c/windows/system32/kernel32.dll"] = "aarch64-windows/kernel32.dll" },
            new Dictionary<string, string> { ["aarch64-windows/kernel32.dll"] = "kernel32 v1" },
            Windows);
        var files = new FlakyPrefixFiles();
        workspace.FreeBytes = folder =>
        {
            Assert.True(Directory.Exists(folder));
            return (files.Clones == 0 ? before : after) * 1024 * 1024;
        };

        await workspace.Install(files);

        var line = Assert.Single(workspace.Log.Lines, line => line.Message.StartsWith("Materialized 1 files", StringComparison.Ordinal));
        Assert.EndsWith(" ms." + expected, line.Message, StringComparison.Ordinal);

        // An update reads another way, because the old copies go meanwhile, so its line says that it is one.
        workspace.MakeMaterializedTemplate(
            2,
            s_version2,
            new Dictionary<string, string> { ["drive_c/windows/system32/kernel32.dll"] = "aarch64-windows/kernel32.dll" },
            new Dictionary<string, string> { ["aarch64-windows/kernel32.dll"] = "kernel32 v2" },
            Windows);
        files = new FlakyPrefixFiles();

        await workspace.Install(files);

        line = workspace.Log.Lines.Last(line => line.Message.StartsWith("Materialized 1 files", StringComparison.Ordinal));
        Assert.EndsWith(" ms, in place of the old ones." + expected, line.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMissingSourceFailsTheInstallCleanlyWithItsReason()
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeMaterializedTemplate(
            1,
            s_version1,
            new Dictionary<string, string>
            {
                ["drive_c/windows/system32/kernel32.dll"] = "aarch64-windows/kernel32.dll",
                ["drive_c/windows/system32/gone.dll"] = "aarch64-windows/gone.dll",
            },
            new Dictionary<string, string> { ["aarch64-windows/kernel32.dll"] = "kernel32 v1" },
            Windows);

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Failed, result.Outcome);
        Assert.Equal("materialize source missing: aarch64-windows/gone.dll", result.FailureReason);
        Assert.False(result.PrefixExists);
        Assert.False(Directory.Exists(workspace.Prefix));
        Assert.False(Directory.Exists(Path.Combine(workspace.PrefixesFolder, ".staging-shared")));
        Assert.DoesNotContain(workspace.Log.Lines, line => line.Message.Contains(workspace.Container, StringComparison.OrdinalIgnoreCase));

        // With the source in place the next run installs.
        PrefixWorkspace.Write(workspace.WineFolder, "aarch64-windows/gone.dll", "gone");
        var again = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Installed, again.Outcome);
        Assert.Contains("drive_c/windows/system32/gone.dll=gone", PrefixWorkspace.Tree(workspace.Prefix));
    }

    [Fact]
    public async Task AnUpdateMaterializesTheListedFilesAgainAndDropsWhatTheTemplateNoLongerNames()
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeMaterializedTemplate(
            1,
            s_version1,
            new Dictionary<string, string>
            {
                ["drive_c/windows/system32/kernel32.dll"] = "aarch64-windows/kernel32.dll",
                ["drive_c/windows/system32/dropped.dll"] = "aarch64-windows/ntdll.dll",
                ["outside/scope.dll"] = "aarch64-windows/ntdll.dll",
            },
            new Dictionary<string, string>
            {
                ["aarch64-windows/kernel32.dll"] = "kernel32 v1",
                ["aarch64-windows/ntdll.dll"] = "ntdll v1",
            },
            Windows);
        await workspace.Install();
        PrefixWorkspace.Write(workspace.Prefix, "drive_c/users/paneport/save.dat", "progress");
        workspace.MakeMaterializedTemplate(
            2,
            s_version2,
            new Dictionary<string, string>
            {
                ["drive_c/windows/system32/kernel32.dll"] = "aarch64-windows/kernel32.dll",
                ["drive_c/windows/system32/added.dll"] = "aarch64-windows/ntdll.dll",
                ["outside/scope.dll"] = "aarch64-windows/ntdll.dll",
            },
            new Dictionary<string, string>
            {
                ["aarch64-windows/kernel32.dll"] = "kernel32 v2",
                ["aarch64-windows/ntdll.dll"] = "ntdll v2",
            },
            Windows);

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Updated, result.Outcome);
        Assert.True(result.MaterializedFiles > 0);
        var tree = PrefixWorkspace.Tree(workspace.Prefix);
        Assert.Contains("drive_c/windows/system32/kernel32.dll=kernel32 v2", tree);
        Assert.Contains("drive_c/windows/system32/added.dll=ntdll v2", tree);
        Assert.DoesNotContain(tree, entry => entry.StartsWith("drive_c/windows/system32/dropped.dll", StringComparison.Ordinal));
        Assert.DoesNotContain(tree, entry => entry.Contains(".paneport-tmp", StringComparison.Ordinal));
        Assert.Contains("drive_c/users/paneport/save.dat=progress", tree);

        // A file outside the folders that the marker replaces is not touched by an update.
        Assert.Contains("outside/scope.dll=ntdll v1", tree);
    }

    [Fact]
    public async Task AnUpdateWithAMissingSourceChangesNothing()
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeMaterializedTemplate(
            1,
            s_version1,
            new Dictionary<string, string> { ["drive_c/windows/system32/kernel32.dll"] = "aarch64-windows/kernel32.dll" },
            new Dictionary<string, string> { ["aarch64-windows/kernel32.dll"] = "kernel32 v1" },
            Windows);
        await workspace.Install();
        var before = PrefixWorkspace.Tree(workspace.Prefix);
        workspace.MakeMaterializedTemplate(
            2,
            s_version2,
            new Dictionary<string, string> { ["drive_c/windows/system32/kernel32.dll"] = "aarch64-windows/missing.dll" },
            new Dictionary<string, string>(),
            Windows);

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Failed, result.Outcome);
        Assert.Equal("materialize source missing: aarch64-windows/missing.dll", result.FailureReason);
        Assert.Equal(before, PrefixWorkspace.Tree(workspace.Prefix));
    }

    // R53BUILD-2: an update removes what the previous template put there and the new one lacks,
    // and nothing that a guest or a runtime component installed under the replaced folder.
    [Fact]
    public async Task AnUpdateKeepsWhatAGuestInstalledUnderTheReplacedFolderAndRemovesWhatTheOldTemplateHad()
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeTemplate(1, s_version1, Windows);
        await workspace.Install();
        PrefixWorkspace.Write(workspace.Prefix, "drive_c/windows/system32/gecko/wine_gecko.dll", "gecko");
        PrefixWorkspace.Write(workspace.Prefix, "drive_c/windows/Fonts/arial.ttf", "font");
        PrefixWorkspace.Write(workspace.Prefix, "drive_c/windows/system32/vcruntime140.dll", "redistributable");
        workspace.MakeTemplate(2, s_version2, Windows);

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Updated, result.Outcome);
        var tree = PrefixWorkspace.Tree(workspace.Prefix);
        Assert.Contains("drive_c/windows/system32/gecko/wine_gecko.dll=gecko", tree);
        Assert.Contains("drive_c/windows/Fonts/arial.ttf=font", tree);
        Assert.Contains("drive_c/windows/system32/vcruntime140.dll=redistributable", tree);
        Assert.DoesNotContain(tree, entry => entry.StartsWith("drive_c/windows/system32/old.dll", StringComparison.Ordinal));
        Assert.Contains("drive_c/windows/system32/new.dll=new", tree);

        // The list moved on with the template: the guest's files are not on it, so no later update takes them.
        var list = workspace.ListOf();
        Assert.Contains("drive_c/windows/system32/new.dll", list);
        Assert.DoesNotContain("drive_c/windows/system32/old.dll", list);
        Assert.DoesNotContain("drive_c/windows/system32/gecko/wine_gecko.dll", list);

        // A third template that drops new.dll again removes it and still keeps the guest's files.
        var version3 = new Dictionary<string, string>(s_version2);
        version3.Remove("drive_c/windows/system32/new.dll");
        workspace.MakeTemplate(3, version3, Windows);
        await workspace.Install();
        var again = PrefixWorkspace.Tree(workspace.Prefix);
        Assert.DoesNotContain(again, entry => entry.StartsWith("drive_c/windows/system32/new.dll", StringComparison.Ordinal));
        Assert.Contains("drive_c/windows/system32/gecko/wine_gecko.dll=gecko", again);
    }

    [Fact]
    public async Task AnUpdateTakesTheFolderOfADroppedFileOnlyWhenItIsEmpty()
    {
        using var workspace = new PrefixWorkspace();
        var version1 = new Dictionary<string, string>(s_version1) { ["drive_c/windows/legacy/a.dll"] = "a", ["drive_c/windows/legacy2/b.dll"] = "b" };
        workspace.MakeTemplate(1, version1, Windows);
        await workspace.Install();
        PrefixWorkspace.Write(workspace.Prefix, "drive_c/windows/legacy2/guest.dll", "guest");
        workspace.MakeTemplate(2, s_version2, Windows);

        await workspace.Install();

        var tree = PrefixWorkspace.Tree(workspace.Prefix);
        Assert.DoesNotContain(tree, entry => entry.StartsWith("drive_c/windows/legacy/", StringComparison.Ordinal));
        Assert.DoesNotContain("drive_c/windows/legacy/", tree);
        Assert.Contains("drive_c/windows/legacy2/guest.dll=guest", tree);
        Assert.DoesNotContain(tree, entry => entry.StartsWith("drive_c/windows/legacy2/b.dll", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnUpdateHandlesAMaterializedFileThatTheOldTemplateHadLikeATemplateFile()
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeMaterializedTemplate(
            1,
            s_version1,
            new Dictionary<string, string>
            {
                ["drive_c/windows/system32/kernel32.dll"] = "aarch64-windows/kernel32.dll",
                ["drive_c/windows/system32/dropped.dll"] = "aarch64-windows/ntdll.dll",
            },
            new Dictionary<string, string>
            {
                ["aarch64-windows/kernel32.dll"] = "kernel32 v1",
                ["aarch64-windows/ntdll.dll"] = "ntdll v1",
            },
            Windows);
        await workspace.Install();
        PrefixWorkspace.Write(workspace.Prefix, "drive_c/windows/system32/guest.dll", "guest");
        Assert.Contains("drive_c/windows/system32/dropped.dll", workspace.ListOf());
        workspace.MakeMaterializedTemplate(
            2,
            s_version2,
            new Dictionary<string, string> { ["drive_c/windows/system32/kernel32.dll"] = "aarch64-windows/kernel32.dll" },
            new Dictionary<string, string> { ["aarch64-windows/kernel32.dll"] = "kernel32 v2" },
            Windows);

        await workspace.Install();

        var tree = PrefixWorkspace.Tree(workspace.Prefix);
        Assert.Contains("drive_c/windows/system32/kernel32.dll=kernel32 v2", tree);
        Assert.DoesNotContain(tree, entry => entry.StartsWith("drive_c/windows/system32/dropped.dll", StringComparison.Ordinal));
        Assert.Contains("drive_c/windows/system32/guest.dll=guest", tree);
    }

    [Fact]
    public async Task AnUpdateOfAPrefixWithoutAListRemovesOnlyTemporaryFiles()
    {
        using var workspace = new PrefixWorkspace();
        workspace.MakeTemplate(1, s_version1, Windows);
        await workspace.Install();
        File.Delete(Path.Combine(workspace.Prefix, TemplateFileList.FileName));
        PrefixWorkspace.Write(workspace.Prefix, "drive_c/windows/system32/a.dll.paneport-tmp", "half");
        workspace.MakeTemplate(2, s_version2, Windows);

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Updated, result.Outcome);
        var tree = PrefixWorkspace.Tree(workspace.Prefix);
        Assert.Contains("drive_c/windows/system32/old.dll=old", tree);
        Assert.DoesNotContain(tree, entry => entry.Contains(".paneport-tmp", StringComparison.Ordinal));
        Assert.Contains("drive_c/windows/system32/new.dll", workspace.ListOf());
    }

    // R53BUILD-5: the clones of the materialized files are the bulk of an install, and they stop
    // in the middle as well as the copies of the template's own files.
    [Fact]
    public async Task AFirstInstallThatStopsInTheMiddleOfMaterializingLeavesNoPrefixAndTheNextRunCompletesIt()
    {
        using var workspace = new PrefixWorkspace();
        MakeThreeMaterialized(workspace, 1, "v1");

        var failed = await workspace.Install(new FlakyPrefixFiles(failAfterClones: 1));

        Assert.Equal(PrefixInstallOutcome.Failed, failed.Outcome);
        Assert.Equal("IOException", failed.FailureReason);
        Assert.False(Directory.Exists(workspace.Prefix));

        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Installed, result.Outcome);
        var tree = PrefixWorkspace.Tree(workspace.Prefix);
        Assert.Contains("drive_c/windows/system32/one.dll=one v1", tree);
        Assert.Contains("drive_c/windows/system32/two.dll=two v1", tree);
        Assert.Contains("drive_c/windows/system32/three.dll=three v1", tree);
        Assert.DoesNotContain(tree, entry => entry.Contains(".paneport-tmp", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnUpdateThatStopsInTheMiddleOfMaterializingKeepsTheOldMarkerAndTheNextRunCompletesIt()
    {
        using var workspace = new PrefixWorkspace();
        MakeThreeMaterialized(workspace, 1, "v1");
        await workspace.Install();
        PrefixWorkspace.Write(workspace.Prefix, "drive_c/windows/system32/guest.dll", "guest");
        MakeThreeMaterialized(workspace, 2, "v2");

        var failed = await workspace.Install(new FlakyPrefixFiles(failAfterClones: 1));

        Assert.Equal(PrefixInstallOutcome.Failed, failed.Outcome);
        Assert.True(TemplateMarker.TryParse(File.ReadAllBytes(Path.Combine(workspace.Prefix, TemplateMarker.FileName)), out var stillOld, out _));
        Assert.Equal(1, stillOld!.Version);

        // The interrupted clone left a temporary file or a half-replaced set; the next run repeats all of it.
        var result = await workspace.Install();

        Assert.Equal(PrefixInstallOutcome.Updated, result.Outcome);
        var tree = PrefixWorkspace.Tree(workspace.Prefix);
        Assert.Contains("drive_c/windows/system32/one.dll=one v2", tree);
        Assert.Contains("drive_c/windows/system32/two.dll=two v2", tree);
        Assert.Contains("drive_c/windows/system32/three.dll=three v2", tree);
        Assert.Contains("drive_c/windows/system32/guest.dll=guest", tree);
        Assert.DoesNotContain(tree, entry => entry.Contains(".paneport-tmp", StringComparison.Ordinal));
    }

    private static void MakeThreeMaterialized(PrefixWorkspace workspace, int version, string label) =>
        workspace.MakeMaterializedTemplate(
            version,
            version == 1 ? s_version1 : s_version2,
            new Dictionary<string, string>
            {
                ["drive_c/windows/system32/one.dll"] = "aarch64-windows/one.dll",
                ["drive_c/windows/system32/two.dll"] = "aarch64-windows/two.dll",
                ["drive_c/windows/system32/three.dll"] = "aarch64-windows/three.dll",
            },
            new Dictionary<string, string>
            {
                ["aarch64-windows/one.dll"] = "one " + label,
                ["aarch64-windows/two.dll"] = "two " + label,
                ["aarch64-windows/three.dll"] = "three " + label,
            },
            Windows);

    [Theory]
    [InlineData("")]
    [InlineData("../shared")]
    [InlineData("a/b")]
    [InlineData(".staging-x")]
    public async Task ANameThatCouldLeaveThePrefixesFolderIsRefused(string name)
    {
        using var workspace = new PrefixWorkspace();
        var installer = workspace.Installer();

        await Assert.ThrowsAnyAsync<ArgumentException>(() => installer.InstallAsync(name, CancellationToken.None));
    }
}
