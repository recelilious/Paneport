// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.Versioning;
using Paneport.Core.Logging;
using Paneport.Core.Steam;
using Paneport.Steam.Dock;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Steam.Tests;

// S8.2.5: Valve's cached login state is deleted from the prefixes at the app's launch, after a Dock
// session and at sign-out, and nothing else is (C-0007 section 3, docs/design/dock-host.md). The
// files are synthetic; the prefixes are temporary folders.
public sealed class ValveClientCacheTests : IDisposable
{
    private const string Client = "drive_c/Program Files (x86)/Steam";

    private static readonly string[] s_listedInClient =
        ["ssfn1234", "ssfn5678", "config/config.vdf", "config/loginusers.vdf", "local.vdf"];

    private static readonly string[] s_users = ["alice", "bob"];

    private static readonly string[] s_listedInUser = ["AppData/Local/Steam/local.vdf"];

    private static readonly string[] s_notListed =
    [
        "userdata/1000/config/localconfig.vdf",
        "userdata/1000/local.vdf",
        "steamapps/appmanifest_1.acf",
        "steamapps/common/Game/ssfn1",
        "steamapps/common/Game/config/config.vdf",
        "config/DialogConfig.vdf",
        "sub/ssfn1",
        "sub/local.vdf",
        "appcache/appinfo.vdf",
        "steam.exe",
    ];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "paneport-tests-" + Guid.NewGuid().ToString("N"));
    private readonly RecordingLog _log = new();
    private readonly ValveClientCache _cache;

    public ValveClientCacheTests()
    {
        Directory.CreateDirectory(PrefixesRoot);
        _cache = new ValveClientCache(PrefixesRoot, _log);
    }

    private string PrefixesRoot => Path.Combine(_root, "prefixes");

    public void Dispose()
    {
        // A junction or a link is removed before the tree, so that nothing outside is touched.
        // A link to a folder reads as a folder, and Directory.Delete removes only the link; a link
        // to a file is no folder, and Directory.Delete would throw for it, so File.Delete takes it.
        foreach (var path in LinksUnder(_root))
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path);
            }
            else
            {
                File.Delete(path);
            }
        }

        Directory.Delete(_root, true);
    }

    // The links under a folder, found without entering any of them.
    private static List<string> LinksUnder(string folder)
    {
        var links = new List<string>();
        foreach (var path in Directory.GetFileSystemEntries(folder))
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            {
                links.Add(path);
            }
            else if (Directory.Exists(path))
            {
                links.AddRange(LinksUnder(path));
            }
        }

        return links;
    }

    [Fact]
    public void EveryListedFileIsDeletedAtTheLaunch()
    {
        var prefix = PlantedPrefix("shared");
        var second = PlantedPrefix("second");

        var result = _cache.CleanAllPrefixes();

        Assert.Equal(new ValveCacheCleanResult(2 * (s_listedInClient.Length + 2 * s_listedInUser.Length), 0, 0), result);
        AssertListedGone(prefix);
        AssertListedGone(second);
        AssertOthersStay(prefix);
        AssertOthersStay(second);
    }

    [Fact]
    public async Task EveryListedFileIsDeletedWhenTheSignOutStepRuns()
    {
        var library = new FakeSteamLibrary();
        var first = PlantedPrefix("shared");
        var second = PlantedPrefix("second");
        _cache.RegisterSignOutStep(library);
        Assert.Single(library.SignOutSteps);

        await library.SignOutAsync(TestContext.Current.CancellationToken);

        AssertListedGone(first);
        AssertListedGone(second);
        AssertOthersStay(first);
        AssertOthersStay(second);
    }

    [Fact]
    public void OnlyTheSessionsPrefixIsCleanedWhenItsSessionEnds()
    {
        var session = PlantedPrefix("shared");
        var other = PlantedPrefix("second");

        var result = _cache.CleanPrefix(session);

        Assert.Equal(new ValveCacheCleanResult(s_listedInClient.Length + 2 * s_listedInUser.Length, 0, 0), result);
        AssertListedGone(session);
        AssertOthersStay(session);
        foreach (var relative in ListedFiles())
        {
            Assert.True(File.Exists(Path.Combine(other, relative)), relative);
        }
    }

    [Fact]
    public void NamesAreMatchedIgnoringCaseAndSsfnIsNotMatchedInAnotherFolder()
    {
        var prefix = Plant("shared", [], [], "drive_c/Program Files (x86)/STEAM/CONFIG/Config.VDF", "drive_c/Program Files (x86)/Steam/SSFN99");

        var result = _cache.CleanPrefix(prefix);

        Assert.Equal(2, result.Deleted);
        Assert.False(File.Exists(Path.Combine(prefix, "drive_c/Program Files (x86)/STEAM/CONFIG/Config.VDF")));
    }

    [Fact]
    public void AMissingClientFolderOrUsersFolderIsFine()
    {
        var empty = Path.Combine(PrefixesRoot, "empty");
        Directory.CreateDirectory(empty);
        var onlyUsers = Plant("only-users", [], ["AppData/Local/Steam/local.vdf"]);
        var onlyClient = Plant("only-client", ["ssfn1"], []);
        Directory.CreateDirectory(Path.Combine(PrefixesRoot, "no-drive"));

        var result = _cache.CleanAllPrefixes();

        Assert.Equal(new ValveCacheCleanResult(3, 0, 0), result);
        Assert.Equal(new ValveCacheCleanResult(0, 0, 0), new ValveClientCache(Path.Combine(_root, "absent"), _log).CleanAllPrefixes());
        Assert.Equal(new ValveCacheCleanResult(0, 0, 0), _cache.CleanPrefix(Path.Combine(PrefixesRoot, "never-made")));
        Assert.False(File.Exists(Path.Combine(onlyUsers, "drive_c/users/alice/AppData/Local/Steam/local.vdf")));
        Assert.False(File.Exists(Path.Combine(onlyClient, Client, "ssfn1")));
    }

    [Fact]
    public void ANameThatIsAFolderOrALinkIsNeverDeleted()
    {
        var prefix = Plant("shared", [], []);
        var clientFolder = Path.Combine(prefix, Client);
        Directory.CreateDirectory(Path.Combine(clientFolder, "ssfn-folder", "inner"));
        File.WriteAllText(Path.Combine(clientFolder, "ssfn-folder", "inner", "keep.txt"), "synthetic");

        var result = _cache.CleanPrefix(prefix);

        Assert.Equal(new ValveCacheCleanResult(0, 1, 0), result);
        Assert.True(File.Exists(Path.Combine(clientFolder, "ssfn-folder", "inner", "keep.txt")));
    }

    [Fact]
    public void AFolderLinkToAFolderOutsideThePrefixIsNotFollowed()
    {
        var prefix = Plant("shared", [], []);
        var outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(Path.Combine(outside, "config"));
        var outsideFiles = new[] { "ssfn1", "local.vdf", "config/config.vdf", "config/loginusers.vdf" };
        foreach (var name in outsideFiles)
        {
            File.WriteAllText(Path.Combine(outside, name), "synthetic");
        }

        // The link is the client folder itself, so that every listed name of the client lies behind it.
        var driveC = Path.Combine(prefix, "drive_c");
        Directory.CreateDirectory(Path.Combine(driveC, "Program Files (x86)"));
        if (!LinkSupport.TryCreateFolderLink(Path.Combine(driveC, "Program Files (x86)", "Steam"), outside))
        {
            // This system does not let the test create links (Windows without developer mode).
            Assert.Skip("This system does not let the test create links.");
            return;
        }

        var result = _cache.CleanPrefix(prefix);

        Assert.Equal(new ValveCacheCleanResult(0, 1, 0), result);
        foreach (var name in outsideFiles)
        {
            Assert.True(File.Exists(Path.Combine(outside, name)), name);
        }
    }

    [Fact]
    public void AUsersFolderLinkIsNotFollowed()
    {
        var prefix = Plant("shared", [], []);
        var outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(Path.Combine(outside, "AppData", "Local", "Steam"));
        File.WriteAllText(Path.Combine(outside, "AppData", "Local", "Steam", "local.vdf"), "synthetic");
        var users = Path.Combine(prefix, "drive_c", "users");
        Directory.CreateDirectory(users);
        if (!LinkSupport.TryCreateFolderLink(Path.Combine(users, "linked"), outside))
        {
            Assert.Skip("This system does not let the test create a link to a folder.");
            return;
        }

        var result = _cache.CleanPrefix(prefix);

        Assert.Equal(new ValveCacheCleanResult(0, 1, 0), result);
        Assert.True(File.Exists(Path.Combine(outside, "AppData", "Local", "Steam", "local.vdf")));
    }

    [Fact]
    public void ALinkedLocalFileIsNotFollowed()
    {
        var prefix = Plant("shared", [], []);
        var outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "target.vdf"), "synthetic");
        var clientFolder = Path.Combine(prefix, Client);
        Directory.CreateDirectory(clientFolder);
        if (!LinkSupport.TryCreateFileLink(Path.Combine(clientFolder, "local.vdf"), Path.Combine(outside, "target.vdf")))
        {
            // Windows without developer mode or administrator rights makes no link to a file.
            Assert.Skip("This system does not let the test create a link to a file.");
            return;
        }

        var result = _cache.CleanPrefix(prefix);

        Assert.Equal(new ValveCacheCleanResult(0, 1, 0), result);
        Assert.True(File.Exists(Path.Combine(outside, "target.vdf")));
        Assert.True((File.GetAttributes(Path.Combine(clientFolder, "local.vdf")) & FileAttributes.ReparsePoint) != 0);
    }

    [Fact]
    public void AFolderLinkInThePrefixesFolderIsNotCleaned()
    {
        var outside = Path.Combine(_root, "outside-prefix");
        Directory.CreateDirectory(Path.Combine(outside, Client));
        File.WriteAllText(Path.Combine(outside, Client, "ssfn1"), "synthetic");
        if (!LinkSupport.TryCreateFolderLink(Path.Combine(PrefixesRoot, "linked"), outside))
        {
            Assert.Skip("This system does not let the test create links.");
            return;
        }

        var result = _cache.CleanAllPrefixes();

        Assert.Equal(new ValveCacheCleanResult(0, 1, 0), result);
        Assert.True(File.Exists(Path.Combine(outside, Client, "ssfn1")));
    }

    [Fact]
    public void AFileThatCannotBeDeletedIsCountedTheOthersGoAndTheLogHoldsNoPath()
    {
        // The file that fails is alone in its folder, so that the counts are the same where a read-only
        // folder is what makes it fail.
        var prefix = Plant("alice-private", ["ssfn1", "ssfn2", "config/loginusers.vdf", "local.vdf"], ["AppData/Local/Steam/local.vdf"]);
        using var holder = HoldFile(prefix);
        if (holder is null)
        {
            Assert.Skip("This system cannot make a file that fails to delete.");
            return;
        }

        var result = _cache.CleanAllPrefixes();

        Assert.Equal(1, result.Failed);
        Assert.Equal(5, result.Deleted);
        Assert.NotEmpty(_log.Lines);
        foreach (var line in _log.Lines)
        {
            Assert.DoesNotContain(_root, line.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("alice", line.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ssfn", line.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("vdf", line.Message, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains(_log.Lines, line => line.Message.Contains("deleted 5, skipped 0, failed 1", StringComparison.Ordinal));
        Assert.Contains(_log.Lines, line => line.Level == LogLevel.Warning && line.Message.Contains("failed with", StringComparison.Ordinal));
    }

    [Fact]
    public void AFolderThatIsNoPrefixUnderThePrefixesFolderIsLeftAlone()
    {
        var elsewhere = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(Path.Combine(elsewhere, Client));
        File.WriteAllText(Path.Combine(elsewhere, Client, "ssfn1"), "synthetic");
        var badName = Plant("not.a.prefix", ["ssfn1"], []);
        var deeper = Plant("shared", ["ssfn1"], []);
        var nested = Path.Combine(deeper, "drive_c");

        foreach (var folder in new[] { elsewhere, badName, nested, PrefixesRoot })
        {
            Assert.Equal(new ValveCacheCleanResult(0, 1, 0), _cache.CleanPrefix(folder));
        }

        Assert.True(File.Exists(Path.Combine(elsewhere, Client, "ssfn1")));
        Assert.True(File.Exists(Path.Combine(badName, Client, "ssfn1")));
        Assert.True(File.Exists(Path.Combine(deeper, Client, "ssfn1")));
        Assert.Equal(new ValveCacheCleanResult(1, 0, 0), _cache.CleanPrefix(deeper + Path.DirectorySeparatorChar));
        Assert.All(_log.Lines.Where(line => line.Level == LogLevel.Warning), line => Assert.DoesNotContain(_root, line.Message, StringComparison.Ordinal));
    }

    [Fact]
    public void TheLogOfAnOrdinaryCleanupHoldsCountsOnly()
    {
        var prefix = PlantedPrefix("alice-private");

        _ = _cache.CleanAllPrefixes();

        var line = Assert.Single(_log.Lines);
        Assert.Equal(LogLevel.Information, line.Level);
        Assert.Contains("deleted 7, skipped 0, failed 0", line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(prefix, line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("alice", line.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheClientFolderIsAParameterAndMustBeAPlainRelativePath()
    {
        var prefix = Plant("shared", [], [], "drive_c/Steam/ssfn1", "drive_c/Steam/config/config.vdf");
        var cache = new ValveClientCache(PrefixesRoot, _log, "drive_c/Steam");

        var result = cache.CleanPrefix(prefix);

        Assert.Equal(2, result.Deleted);
        Assert.Equal("drive_c/Program Files (x86)/Steam", ValveClientCache.DefaultClientFolder);
        foreach (var bad in new[] { "../Steam", "drive_c//Steam", "/drive_c/Steam", "C:/Steam", "drive_c\\Steam", "drive_c/Steam/userdata", "Steamapps" })
        {
            Assert.Throws<ArgumentException>(() => new ValveClientCache(PrefixesRoot, _log, bad));
        }
    }

    [Fact]
    public void TheTableHoldsLoginStateOnly()
    {
        var names = ValveClientCache.Entries.Select(entry => (entry.Root, entry.Folder, entry.Name, entry.NameIsPrefix)).ToArray();

        Assert.Equal(
            [
                (ValveCacheRoot.ClientFolder, string.Empty, "ssfn", true),
                (ValveCacheRoot.ClientFolder, "config", "config.vdf", false),
                (ValveCacheRoot.ClientFolder, "config", "loginusers.vdf", false),
                (ValveCacheRoot.ClientFolder, string.Empty, "local.vdf", false),
                (ValveCacheRoot.WineUserFolder, "AppData/Local/Steam", "local.vdf", false),
            ],
            names);
    }

    // The listed files, relative to a prefix, for both Wine users that PlantedPrefix makes.
    private static IEnumerable<string> ListedFiles() =>
        s_listedInClient.Select(name => $"{Client}/{name}")
            .Concat(s_users.SelectMany(user => s_listedInUser.Select(name => $"drive_c/users/{user}/{name}")));

    private string PlantedPrefix(string name) =>
        Plant(name, s_listedInClient, s_listedInUser, [.. s_notListed.Select(file => $"{Client}/{file}"), "drive_c/users/alice/AppData/Local/Steam/htmlcache/entry", "drive_c/users/alice/Documents/save.dat", "drive_c/users/bob/AppData/Roaming/Other/local.vdf"]);

    // Makes a prefix with files of the client folder and of the Wine users alice and bob, and whole
    // paths besides, each with synthetic content.
    private string Plant(string name, string[] client, string[] user, params string[] wholePaths)
    {
        var prefix = Path.Combine(PrefixesRoot, name);
        Directory.CreateDirectory(prefix);
        var paths = client.Select(file => $"{Client}/{file}")
            .Concat(s_users.SelectMany(who => user.Select(file => $"drive_c/users/{who}/{file}")))
            .Concat(wholePaths);
        foreach (var relative in paths)
        {
            var path = Path.Combine(prefix, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "synthetic " + Path.GetFileName(relative));
        }

        return prefix;
    }

    private static void AssertListedGone(string prefix)
    {
        foreach (var relative in ListedFiles())
        {
            Assert.False(File.Exists(Path.Combine(prefix, relative)), relative);
        }
    }

    private static void AssertOthersStay(string prefix)
    {
        foreach (var relative in s_notListed.Select(file => $"{Client}/{file}")
            .Concat(["drive_c/users/alice/AppData/Local/Steam/htmlcache/entry", "drive_c/users/alice/Documents/save.dat", "drive_c/users/bob/AppData/Roaming/Other/local.vdf"]))
        {
            Assert.True(File.Exists(Path.Combine(prefix, relative)), relative);
        }
    }

    // Makes one listed file fail to delete: on Windows an open handle without sharing, elsewhere a
    // folder that cannot be written to. Returns null where neither can be made.
    private static IDisposable? HoldFile(string prefix)
    {
        var file = Path.Combine(prefix, Client, "config", "loginusers.vdf");
        if (OperatingSystem.IsWindows())
        {
            return new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
        }

        return HoldOnUnix(Path.GetDirectoryName(file)!);
    }

    [UnsupportedOSPlatform("windows")]
    private static Restore? HoldOnUnix(string folder)
    {
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        var probe = Path.Combine(folder, "probe");
        try
        {
            File.WriteAllText(probe, "x");
            File.Delete(probe);
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return new Restore(folder);
        }
    }

    [UnsupportedOSPlatform("windows")]
    private sealed class Restore(string folder) : IDisposable
    {
        public void Dispose() =>
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}

// Makes links for the tests that check that nothing follows them.
internal static class LinkSupport
{
    public static bool TryCreateFolderLink(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return OperatingSystem.IsWindows() && TryCreateJunction(link, target);
        }
    }

    public static bool TryCreateFileLink(string link, string target)
    {
        try
        {
            File.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    // A junction needs no privilege on Windows, and is a link to a folder as far as the code goes.
    private static bool TryCreateJunction(string link, string target)
    {
        var start = new System.Diagnostics.ProcessStartInfo("cmd.exe") { CreateNoWindow = true, UseShellExecute = false };
        start.ArgumentList.Add("/c");
        start.ArgumentList.Add("mklink");
        start.ArgumentList.Add("/J");
        start.ArgumentList.Add(Path.GetFullPath(link));
        start.ArgumentList.Add(Path.GetFullPath(target));
        using var process = System.Diagnostics.Process.Start(start);
        process?.WaitForExit();
        return process is { ExitCode: 0 };
    }
}
