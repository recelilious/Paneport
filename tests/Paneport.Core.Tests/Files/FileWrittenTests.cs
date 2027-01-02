// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using System.Text;
using Paneport.Core.Downloads;
using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Prefixes;
using Paneport.Core.Saves;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Downloads;
using Paneport.Core.Texts;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Files.FileWorkspace;

namespace Paneport.Core.Tests.Files;

// S8.5.30: what the games wrote into their own folders, which the export of the saves copies
// (docs/design/save-export.md section 9.2), over real manifests with real checksums and real files.
public sealed class FileWrittenTests : IDisposable
{
    private const int Mebibyte = 1024 * 1024;

    private readonly FileWorkspace _workspace = new();

    // A time after the last update of the Steam title and after the added title came.
    private static readonly DateTimeOffset s_later = Came.AddHours(1);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task AFileThatNoManifestNamesIsTakenWithTheFoldersAboveIt()
    {
        Install(Depot1().AddFile("data/pack.dat", 10));
        Save(_workspace.Game, "saves/one/slot.sav");
        WriteBytes(_workspace.Game, "saves/one/big.sav", new byte[3 * Mebibyte]);
        Directory.CreateDirectory(At(_workspace.Game, "empty/nothing"));

        var written = Assert.Single(await ListAsync());

        Assert.Equal((TitleId.Steam(App), "Orchard", _workspace.Game, false, 0),
            (written.Title, written.Name, written.Folder, written.IsUnknown, written.LargeFilesChanged));
        Assert.Equal(
            [
                ("saves", PrefixEntryKind.Directory, 0L),
                ("saves/one", PrefixEntryKind.Directory, 0L),
                ("saves/one/big.sav", PrefixEntryKind.File, 3L * Mebibyte),
                ("saves/one/slot.sav", PrefixEntryKind.File, new FileInfo(At(_workspace.Game, "saves/one/slot.sav")).Length),
            ],
            written.Entries.Select(entry => (entry.Path, entry.Kind, entry.Length)));
    }

    [Theory]
    [InlineData("same", false)]
    [InlineData("one byte", true)]
    [InlineData("longer", true)]
    [InlineData("shorter", true)]
    [InlineData("another case", false)]
    [InlineData("another case, one byte", true)]
    public async Task ASmallFileOfSteamsIsTakenOnlyWhenItsContentDiffers(string state, bool taken)
    {
        var depot = Depot1().AddFile("Data/Config.ini", 2500);
        Install(depot);
        var content = depot.ContentOf("Data/Config.ini");
        var path = "Data/Config.ini";
        if (state.StartsWith("another case", StringComparison.Ordinal))
        {
            File.Delete(At(_workspace.Game, path));
            Directory.Delete(At(_workspace.Game, "Data"));
            path = "data/config.INI";
        }

        byte[] changed = [.. content];
        changed[^1] ^= 1;
        WriteBytes(_workspace.Game, path, state switch
        {
            "one byte" or "another case, one byte" => changed,
            "longer" => [.. content, 0],
            "shorter" => content[..^1],
            _ => content,
        });

        var listed = await ListAsync();

        Assert.Equal(taken ? [path] : [], listed.SelectMany(Files));
    }

    [Fact]
    public async Task TheLimitIsOneMebibyte()
    {
        var depot = Depot1()
            .AddFile("small.bin", Mebibyte, chunkSize: Mebibyte)
            .AddFile("large.bin", Mebibyte + 1, chunkSize: Mebibyte);
        Install(depot);
        Change("small.bin", s_later);
        Change("large.bin", s_later);

        var written = Assert.Single(await ListAsync());

        Assert.Equal(["small.bin"], Files(written));
        Assert.Equal(1, written.LargeFilesChanged);
    }

    [Fact]
    public async Task AProgramFileOfSteamsIsNeverTakenNorCounted()
    {
        Install(Depot1()
            .AddFile("orchard.exe", 100)
            .AddFile("bin/engine.DLL", 100)
            .AddFile("filter.sys", 100)
            .AddFile("large.dll", Mebibyte + 1, chunkSize: Mebibyte));
        foreach (var path in (string[])["orchard.exe", "bin/engine.DLL", "filter.sys", "large.dll"])
        {
            Change(path, s_later);
        }

        Assert.Empty(await ListAsync());
    }

    [Fact]
    public async Task ALargeFileIsCountedByItsSizeOrItsTimeAndNeverOpened()
    {
        string[] large = ["other-size.bin", "after.bin", "within.bin", "before.bin"];
        var depot = Depot1().AddFile("small.ini", 100);
        foreach (var name in large)
        {
            depot.AddFile(name, Mebibyte + 10, chunkSize: Mebibyte);
        }

        Install(depot);
        WriteBytes(_workspace.Game, "other-size.bin", new byte[Mebibyte + 11]);
        Date(At(_workspace.Game, "other-size.bin"), Came.AddDays(-1));
        Date(At(_workspace.Game, "after.bin"), Came.AddSeconds(1));
        Date(At(_workspace.Game, "within.bin"), Came.AddMilliseconds(900));

        // A file that is held for one alone cannot be opened, which would make the title unknown.
        var held = large
            .Select(name => new FileStream(At(_workspace.Game, name), FileMode.Open, FileAccess.Read, FileShare.None))
            .ToList();
        try
        {
            var written = Assert.Single(await ListAsync());

            Assert.Equal((false, 2), (written.IsUnknown, written.LargeFilesChanged));
            Assert.Empty(written.Entries);
        }
        finally
        {
            held.ForEach(file => file.Dispose());
        }
    }

    [Fact]
    public async Task WhileAnUpdateIsPutInPlaceTheTimeOfALargeFileSaysNothing()
    {
        var depot = Depot1()
            .AddFile("after.bin", Mebibyte + 10, chunkSize: Mebibyte)
            .AddFile("other-size.bin", Mebibyte + 10, chunkSize: Mebibyte);
        Install(depot);
        Date(At(_workspace.Game, "after.bin"), s_later);
        WriteBytes(_workspace.Game, "other-size.bin", new byte[Mebibyte + 11]);
        _workspace.AddUpdateOf(DownloadPhase.Committing, new SyntheticDepot(Depot, Manifest + 1).AddFile("new.dat", 10));

        var written = Assert.Single(await ListAsync());

        Assert.Equal(1, written.LargeFilesChanged);
    }

    [Theory]
    [InlineData("installed", false)]
    [InlineData("update", false)]
    [InlineData("third", true)]
    public async Task EitherContentOfAFileThatTwoManifestsNameIsSteams(string content, bool taken)
    {
        var installed = Depot1().AddFile("cfg/game.ini", 100, seed: 1);
        var update = new SyntheticDepot(Depot, Manifest + 1).AddFile("cfg/game.ini", 100, seed: 2);
        Install(installed);
        _workspace.AddUpdateOf(DownloadPhase.Downloading, update);
        WriteBytes(_workspace.Game, "cfg/game.ini", content switch
        {
            "installed" => installed.ContentOf("cfg/game.ini"),
            "update" => update.ContentOf("cfg/game.ini"),
            _ => SyntheticDepot.Bytes(100, 3),
        });

        var listed = await ListAsync();

        Assert.Equal(taken ? ["cfg/game.ini"] : [], listed.SelectMany(Files));
    }

    // Two depots can name one file, and the download lets the later one win: the other's content stays Steam's.
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public async Task EitherContentOfAFileThatTwoDepotsNameIsSteams(int seed, bool taken)
    {
        var first = Depot1().AddFile("shared.ini", 100, seed: 1);
        var second = new SyntheticDepot(Depot + 1, Manifest).AddFile("shared.ini", 120, seed: 2);
        Install(first, second);
        WriteBytes(_workspace.Game, "shared.ini", SyntheticDepot.Bytes(seed == 2 ? 120 : 100, seed));

        var listed = await ListAsync();

        Assert.Equal(taken ? ["shared.ini"] : [], listed.SelectMany(Files));
    }

    [Fact]
    public async Task AFileThatAnUnfinishedUpdateBroughtIsSteams()
    {
        var update = new SyntheticDepot(Depot, Manifest + 1)
            .AddFile("brought.dat", 100)
            .AddFile("brought-large.dat", Mebibyte + 10, chunkSize: Mebibyte);
        Install(Depot1().AddFile("data/pack.dat", 10));
        _workspace.AddUpdateOf(DownloadPhase.Downloading, update);
        update.WriteTo(_workspace.Game);
        Date(At(_workspace.Game, "brought-large.dat"), Came.AddDays(-1));

        Assert.Empty(await ListAsync());
    }

    [Fact]
    public async Task AFileChangedBeforeAnUpdateIsStillTaken()
    {
        Install(Depot1().AddFile("profile.dat", 100));
        Change("profile.dat", Came.AddDays(-30));

        Assert.Equal(["profile.dat"], Files(Assert.Single(await ListAsync())));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("damaged")]
    [InlineData("refused by the plan")]
    [InlineData("damaged record of a download")]
    public async Task AManifestThatCannotBeReadMakesTheTitleUnknown(string state)
    {
        var depot = Depot1().AddFile("data/pack.dat", 10);
        Install(depot);
        var manifest = Path.Combine(
            _workspace.Folders.InstalledManifestsOf(App), DownloadFolder.ManifestNameOf(depot.Version(App)));
        switch (state)
        {
            case "missing":
                File.Delete(manifest);
                break;
            case "damaged":
                File.WriteAllText(manifest, "no manifest");
                break;
            case "refused by the plan":
                // Its one chunk begins after the file does, so there is a gap.
                var chunk = SyntheticDepot.MakeChunk(SyntheticDepot.Bytes(10, 1), 10);
                depot.AddRaw(new ManifestFile("gap.dat", 20, false, [chunk]));
                File.WriteAllBytes(manifest, ManifestFileFormat.Write(depot.Manifest()));
                break;
            case "damaged record of a download":
                Write(_workspace.Folders.DownloadOf(App), DownloadFolder.RecordName, "no record");
                break;
        }

        Save(_workspace.Game, "slot.sav");
        WriteBytes(_workspace.Game, "large.bin", new byte[Mebibyte + 1]);
        Save(_workspace.AddAddedTitle(), "slot.sav");

        var listed = await ListAsync();

        Assert.Equal([(TitleId.Local("lantern"), false), (TitleId.Steam(App), true)],
            listed.Select(written => (written.Title, written.IsUnknown)));
        Assert.Equal((0, 0), (listed[1].Entries.Count, listed[1].LargeFilesChanged));
        Assert.Equal(["slot.sav"], Files(listed[0]));
    }

    // Such a title is no place of the file manager's, so nothing of its folder is taken. It is named all the same.
    [Theory]
    [InlineData("no manifest")]
    [InlineData("\"AppState\" { \"appid\" \"4100000999\" }")]
    [InlineData("")]
    public async Task AnAppManifestThatCannotBeReadNamesItsTitle(string content)
    {
        Install(Depot1().AddFile("data/pack.dat", 10));
        Write(_workspace.Folders.SteamApps, Path.GetFileName(_workspace.Folders.AppManifestOf(App + 10)), content);
        Save(_workspace.AddAddedTitle(), "slot.sav");
        var manager = _workspace.Manager();

        var all = await manager.ListWrittenAsync(null, Token);
        var one = await manager.ListWrittenAsync(TitleId.Steam(App + 10), Token);

        Assert.Equal(
            [(TitleId.Local("lantern"), false), (TitleId.Steam(App + 10), true)],
            all.Select(written => (written.Title, written.IsUnknown)));
        var named = Assert.Single(one);
        Assert.Equal(
            (TitleId.Steam(App + 10), LibraryTexts.UnnamedApp(App + 10), true, 0, 0),
            (named.Title, named.Name, named.IsUnknown, named.Entries.Count, named.LargeFilesChanged));
        Assert.Equal(named.Name, all[1].Name);

        // Another title's export says nothing of it.
        Assert.Single(await manager.ListWrittenAsync(TitleId.Local("lantern"), Token), written => !written.IsUnknown);
        Assert.Empty(await manager.ListWrittenAsync(TitleId.Steam(App), Token));
    }

    [Fact]
    public async Task AnAddedTitleGivesWhatIsNewerThanItsArrival()
    {
        var folder = _workspace.AddAddedTitle();
        foreach (var (name, time) in new[]
        {
            ("older.sav", Came.AddSeconds(-1)), ("equal.sav", Came), ("newer.sav", Came.AddSeconds(1)),
        })
        {
            Date(Write(folder, name), time);
        }

        Save(folder, "game/saves/file1.save");

        var written = Assert.Single(await ListAsync());

        Assert.Equal((TitleId.Local("lantern"), "Lantern", folder, false, 0),
            (written.Title, written.Name, written.Folder, written.IsUnknown, written.LargeFilesChanged));
        Assert.Equal(["game", "game/saves", "game/saves/file1.save", "newer.sav"], written.Entries.Select(entry => entry.Path));
    }

    // The phone's clock was ahead at the import and is right now.
    [Fact]
    public async Task AnAddedTitleWhoseArrivalIsStillToComeIsUnknown()
    {
        var time = new FakeTimeProvider();
        using var workspace = new FileWorkspace { Time = time };
        var folder = workspace.AddAddedTitle();
        var title = TitleId.Local("lantern");
        workspace.Uses.Keep(title, time.GetUtcNow().AddDays(5));
        Date(Write(folder, "slot.sav"), time.GetUtcNow());
        using var manager = workspace.Manager();

        var written = Assert.Single(await manager.ListWrittenAsync(title, Token));

        Assert.True(written.IsUnknown);
        Assert.Empty(written.Entries);
    }

    // A play before the arrival: one of the two times came from a wrong clock.
    [Fact]
    public async Task OfAnAddedTitleWithAnUncertainArrivalWhatIsLaterIsTakenAndTheTitleIsNamed()
    {
        var folder = _workspace.AddAddedTitle();
        var title = TitleId.Local("lantern");
        var came = DateTimeOffset.UtcNow.AddDays(-5);
        _workspace.Uses.Keep(title, came, isUncertain: true);
        Date(Write(folder, "before.sav"), came.AddDays(-1));
        Date(Write(folder, "after.sav"), came.AddDays(1));
        using var manager = _workspace.Manager();

        var written = Assert.Single(await manager.ListWrittenAsync(title, Token));

        Assert.True(written.IsUnknown);
        Assert.Equal(["after.sav"], Files(written));
    }

    [Theory]
    [InlineData("no store")]
    [InlineData("no entry")]
    [InlineData("read failed")]
    public async Task AnAddedTitleWithoutItsArrivalIsUnknown(string state)
    {
        using var workspace = new FileWorkspace { KeepsNoTimes = state == "no store" };
        Save(workspace.AddAddedTitle(), "slot.sav");
        if (state != "no store")
        {
            workspace.Uses.Lose(TitleId.Local("lantern"));
            workspace.Uses.ReadFailed = state == "read failed";
        }

        var manager = workspace.Manager();
        var written = Assert.Single(await manager.ListWrittenAsync(null, Token));

        Assert.True(written.IsUnknown);
        Assert.Empty(written.Entries);
    }

    [Theory]
    [InlineData("OUTPUT/Player.LOG")]
    [InlineData("LOG.TXT")]
    [InlineData("TraceBack.TXT")]
    [InlineData("Errors.Txt")]
    [InlineData("Output_Log.TXT")]
    [InlineData("crash.DMP")]
    [InlineData("cache.UPIPELINECACHE")]
    [InlineData("Steam_AutoCloud.VDF")]
    [InlineData("CRASHES/report.sav")]
    [InlineData("crashpad/report.sav")]
    [InlineData("gpucache/data.sav")]
    [InlineData("CODE CACHE/data.sav")]
    [InlineData("dawncache/data.sav")]
    [InlineData("grshadercache/data.sav")]
    [InlineData("SHADERCACHE/data.sav")]
    [InlineData("Shader_Cache/data.sav")]
    [InlineData("COM.UNITY.ADDRESSABLES/data.sav")]
    [InlineData("service worker/CACHESTORAGE/data.sav")]
    [InlineData("SSFN123456")]
    [InlineData("Config/CONFIG.VDF")]
    [InlineData("CONFIG/LoginUsers.vdf")]
    [InlineData("LOCAL.VDF")]
    [InlineData("appdata/local/Steam/data.sav")]
    [InlineData("AppData/LocalLow/STEAM/data.sav")]
    [InlineData("APPDATA/roaming/steam/data.sav")]
    public async Task EachRowOfTheTableStaysInTheApp(string path)
    {
        var folder = _workspace.AddAddedTitle();
        Save(folder, path);
        Save(folder, "deeper/" + path);
        Save(folder, "kept.sav");

        var written = Assert.Single(await ListAsync());

        Assert.Equal(["kept.sav"], Files(written));
    }

    // Ren'Py keeps compiled code there. Another game may keep its saves under that name.
    [Theory]
    [InlineData("renpy", "game/cache/data.sav", false)]
    [InlineData("RenPy", "deeper/GAME/Cache/data.sav", false)]
    [InlineData(null, "game/cache/slot.sav", true)]
    [InlineData("game/renpy", "game/cache/slot.sav", true)]
    [InlineData("renpy", "deeper/game/cache/slot.sav", true)]
    [InlineData("renpy.txt", "game/cache/slot.sav", true)]
    public async Task GameCacheStaysOnlyBesideAFolderOfRenPy(string? renPy, string path, bool taken)
    {
        var folder = _workspace.AddAddedTitle();
        if (renPy is not null)
        {
            // Where the folder of Ren'Py stands beside the one that holds game, or not.
            var above = path.StartsWith("deeper/", StringComparison.Ordinal) && renPy == "RenPy" ? "deeper/" : string.Empty;
            if (renPy == "renpy.txt")
            {
                Save(folder, renPy);
            }
            else
            {
                Directory.CreateDirectory(At(folder, above + renPy));
            }
        }

        Save(folder, path);
        Save(folder, "kept.sav");

        var written = Assert.Single(await ListAsync());

        Assert.Equal(taken, Files(written).Contains(path));
        Assert.Contains("kept.sav", Files(written));
    }

    // Valve's client keeps sign-ins and the account's number in files of many names, so nothing of it goes
    // into an export, but for what lies among its games.
    [Theory]
    [InlineData("", "steam.exe", "steamclient.dll")]
    [InlineData("", "Steam.EXE", "SteamClient64.DLL")]
    [InlineData("tools/Steam/", "steam.exe", "steamclient64.dll")]
    [InlineData("tools/Steam/", "STEAM.EXE", "steamclient.dll")]
    public async Task OfValvesClientOnlyWhatLiesAmongItsGamesIsLookedAt(string client, string program, string library)
    {
        var folder = _workspace.AddAddedTitle();
        Date(Write(folder, client + program, "MZ"), s_later);
        Date(Write(folder, client + library, "MZ"), s_later);
        string[] kept =
        [
            "config/htmlcache/Cookies", "config/libraryfolders.vdf", "userdata/12345678/config/localconfig.vdf",
            "logs/connection_log.txt", "registry.vdf", "appcache/appinfo.vdf",
            "SteamApps/appmanifest_4100000100.acf", "SteamApps/libraryfolders.vdf",
            "SteamApps/workshop/appworkshop_4100000100.acf", "SteamApps/downloading/state.bin", "common/note.txt",
        ];
        foreach (var path in kept)
        {
            Save(folder, client + path);
        }

        Save(folder, client + "SteamApps/common/Tin Kettle/slot.sav");
        Save(folder, "kept.sav");

        var written = Assert.Single(await ListAsync());

        // Beside the client the title's files are its own; where the client is the title's folder, they are
        // the client's.
        string[] taken = client.Length > 0
            ? ["kept.sav", client + "SteamApps/common/Tin Kettle/slot.sav"]
            : ["SteamApps/common/Tin Kettle/slot.sav"];
        Assert.Equal(taken, Files(written));
    }

    [Theory]
    [InlineData("steam.exe")]
    [InlineData("steamclient.dll")]
    [InlineData("steamclient64.dll")]
    public async Task OneFileOfTheClientAloneMakesNoClient(string name)
    {
        var folder = _workspace.AddAddedTitle();
        Date(Write(folder, name, "MZ"), s_later);
        Save(folder, "slot.sav");

        Assert.Equal(["slot.sav"], Files(Assert.Single(await ListAsync())));
    }

    [Fact]
    public async Task NamesThatOnlyLookLikeTheTablesAreTaken()
    {
        var folder = _workspace.AddAddedTitle();
        string[] names =
        [
            "catalog.txt", "logs.txt", "log.txt.sav", "gamecache/a.sav", "cache/a.sav", "mylogs/a.sav", "config.vdf",
            "settings/config.vdf", "config/more/config.vdf", "CacheStorage/a.sav", "Crashes.sav", "Steam/a.sav",
            "game/caches/a.sav",
        ];
        foreach (var name in names)
        {
            Save(folder, name);
        }

        var written = Assert.Single(await ListAsync());

        Assert.Equal(names.Order(StringComparer.Ordinal), Files(written).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task AProgramUnderAnyNameStaysInTheApp()
    {
        Install(Depot1().AddFile("data/pack.dat", 10).AddFile("patched.bin", 10));
        var folder = _workspace.AddAddedTitle();
        foreach (var root in (string[])[folder, _workspace.Game])
        {
            Date(Write(root, "mod.asi", "MZ and more"), s_later);
            Date(Write(root, "plugin.sav", "MZ"), s_later);
            Date(Write(root, "one.sav", "M"), s_later);
            Date(Write(root, "none.sav", string.Empty), s_later);
        }

        // A file of Steam's that changed into a program stays too.
        Date(Write(_workspace.Game, "patched.bin", "MZ patched"), s_later);

        var listed = await ListAsync();

        Assert.Equal(2, listed.Count);
        Assert.All(listed, written => Assert.Equal(["none.sav", "one.sav"], Files(written)));
    }

    // A game keeps its save open while it runs.
    [Fact]
    public async Task AFileThatAnotherHasOpenToWriteIsTaken()
    {
        var folder = _workspace.AddAddedTitle();
        var path = At(folder, "slot.sav");
        Save(folder, "slot.sav");
        using var writer = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);

        Assert.Equal(["slot.sav"], Files(Assert.Single(await ListAsync())));
    }

    [Fact]
    public async Task ALinkIsCountedAndNeverFollowed()
    {
        var folder = _workspace.AddAddedTitle();
        Date(Write(_workspace.Outside, "secret/elsewhere.sav"), s_later);
        Directory.CreateDirectory(At(folder, "saves"));
        Assert.True(LinkSupport.TryCreateFolderLink(At(folder, "saves/away"), At(_workspace.Outside, "secret")));

        // Nothing to copy, so there is nothing to say of the title.
        Assert.Empty(await ListAsync());

        Save(folder, "slot.sav");

        var written = Assert.Single(await ListAsync());

        Assert.Equal(
            [("saves/away", PrefixEntryKind.Symlink), ("slot.sav", PrefixEntryKind.File)],
            written.Entries.Select(entry => (entry.Path, entry.Kind)));

        // Wine keeps a link of a Windows program under a name that ends in a question mark, which Windows does
        // not allow.
        if (!OperatingSystem.IsWindows())
        {
            Save(folder, "kept-by-wine?");
            var links = Assert.Single(await ListAsync()).Entries.Where(entry => entry.Kind == PrefixEntryKind.Symlink);
            Assert.Equal(["kept-by-wine?", "saves/away"], links.Select(entry => entry.Path));
        }
    }

    [Fact]
    public async Task AFolderThatCannotBeListedMakesOnlyItsTitleUnknown()
    {
        var folder = _workspace.AddAddedTitle();
        Save(folder, "slot.sav");
        Save(folder, "shut/other.sav");
        Save(_workspace.AddAddedTitle("pond", "Pond"), "slot.sav");
        using var shut = DiskOfTheTest.Shut(At(folder, "shut"));

        var listed = await ListAsync();

        Assert.Equal(["Lantern", "Pond"], listed.Select(written => written.Name));
        Assert.Equal((true, 0, 0), (listed[0].IsUnknown, listed[0].Entries.Count, listed[0].LargeFilesChanged));
        Assert.Equal((false, "slot.sav"), (listed[1].IsUnknown, Assert.Single(Files(listed[1]))));
        Assert.Contains(_workspace.Log.Lines, line => line.Message.EndsWith("UnauthorizedAccessException.", StringComparison.Ordinal));
    }

    // Only a file that a manifest names is read with a share that a holder can refuse.
    [Fact]
    public async Task AFileThatCannotBeOpenedMakesItsTitleUnknown()
    {
        Install(Depot1().AddFile("profile.dat", 100));
        Change("profile.dat", s_later);
        using var held = new FileStream(At(_workspace.Game, "profile.dat"), FileMode.Open, FileAccess.Read, FileShare.None);

        var written = Assert.Single(await ListAsync());

        Assert.True(written.IsUnknown);
        Assert.Empty(written.Entries);
    }

    // Each <n>/ of kept/ is laid out like the title's folder.
    [Fact]
    public async Task WhatWasPutAsideIsListedByTheRulesOfTheTitlesFolder()
    {
        Install(Depot1()
            .AddFile("data/save.dat", 100)
            .AddFile("data/same.dat", 100, seed: 2)
            .AddFile("data/pack.dat", 2 * Mebibyte)
            .AddFile("game.exe", 100));
        var kept = _workspace.Folders.KeptOf(App);
        Save(kept, "1/data/save.dat");
        Directory.CreateDirectory(At(kept, "2/data"));
        File.Copy(At(_workspace.Game, "data/same.dat"), At(kept, "2/data/same.dat"));

        // Not the manifest's path, whatever its end says.
        Directory.CreateDirectory(At(kept, "3/old/data"));
        File.Copy(At(_workspace.Game, "data/same.dat"), At(kept, "3/old/data/same.dat"));
        Date(Write(kept, "4/game.exe", "not a program by its content"), s_later);
        Date(Write(kept, "5/tool.bin", "MZ"), s_later);
        Save(kept, "6/trace.log");
        WriteBytes(kept, "7/data/pack.dat", new byte[2 * Mebibyte]);
        var before = Snapshot();

        var written = Assert.Single(await ListAsync());

        Assert.Equal((TitleId.Steam(App), kept, true, 1), (written.Title, written.Folder, written.IsPutAside, written.LargeFilesChanged));
        Assert.Equal(["1/data/save.dat", "3/old/data/same.dat"], Files(written).Order(StringComparer.Ordinal));
        Assert.Equal(before, Snapshot());
    }

    // Builds before the layout above put a whole game folder at <n>/<its name>/.
    [Fact]
    public async Task OfAnOldGameFolderThatWasPutAsideTheGamesDataStays()
    {
        Install(Depot1()
            .AddFile("data/pack.dat", 2 * Mebibyte)
            .AddFile("data/table.dat", 100, seed: 2)
            .AddFile("settings.ini", 100, seed: 3));
        var old = "1/" + Path.GetFileName(_workspace.Game) + "/";
        var kept = _workspace.Folders.KeptOf(App);
        foreach (var name in (string[])["data/pack.dat", "data/table.dat"])
        {
            Directory.CreateDirectory(Path.GetDirectoryName(At(kept, old + name))!);
            File.Copy(At(_workspace.Game, name), At(kept, old + name));
        }

        Save(kept, old + "settings.ini");
        Save(kept, old + "saves/slot.sav");
        Save(_workspace.Game, "new.sav");

        var listed = await ListAsync();

        Assert.Equal([false, true], listed.Select(written => written.IsPutAside));
        Assert.Equal(["new.sav"], Files(listed[0]));
        Assert.Equal(
            [old + "saves/slot.sav", old + "settings.ini"],
            Files(listed[1]).Order(StringComparer.Ordinal));
        Assert.Equal(0, listed[1].LargeFilesChanged);
    }

    // A single file is put aside without its neighbours, so those of the title's folder count for the rules.
    [Theory]
    [InlineData("renpy/init.py", "game/cache/slot.sav", false)]
    [InlineData("renpy.txt", "game/cache/slot.sav", true)]
    [InlineData("game/cache/other.sav", "gpucache/slot.sav", false)]
    public async Task ACacheFileThatWasPutAsideStaysWhereItWouldInTheTitlesFolder(string beside, string path, bool taken)
    {
        Install(Depot1().AddFile("data/pack.dat", 10));
        Save(_workspace.Game, beside);
        Save(_workspace.Game, path);
        Save(_workspace.Folders.KeptOf(App), "1/" + path);

        var listed = await ListAsync();

        Assert.Equal(taken, Files(listed[0]).Contains(path));
        Assert.Equal(taken ? ["1/" + path] : [], listed.Where(written => written.IsPutAside).SelectMany(Files));
    }

    [Fact]
    public async Task NothingIsTakenThatWasPutAsideFromValvesClient()
    {
        Install(Depot1().AddFile("data/pack.dat", 10));
        Save(_workspace.Game, "steam.exe");
        Save(_workspace.Game, "steamclient.dll");
        var kept = _workspace.Folders.KeptOf(App);
        Save(kept, "1/config/settings.txt");
        Save(kept, "2/steamapps/common/Other/slot.sav");

        var written = Assert.Single(await ListAsync());

        Assert.Equal(["2/steamapps/common/Other/slot.sav"], Files(written));
    }

    // A build before the present layout put single files aside without the folder above them.
    [Theory]
    [InlineData("1/config.vdf", false)]
    [InlineData("1/LoginUsers.vdf", false)]
    [InlineData("1/data/config.vdf", true)]
    [InlineData("1/settings.vdf", true)]
    public async Task AFileOfTheClientThatLostItsFolderStays(string path, bool taken)
    {
        Install(Depot1().AddFile("data/pack.dat", 10));
        Save(_workspace.Folders.KeptOf(App), path);

        Assert.Equal(taken ? [path] : [], (await ListAsync()).SelectMany(Files));
    }

    [Fact]
    public async Task APutAsideFolderThatCannotBeReadKeepsNothingOfTheTitlesOwnFolderBack()
    {
        Install(Depot1().AddFile("data/pack.dat", 10));
        Save(_workspace.Game, "slot.sav");
        var kept = _workspace.Folders.KeptOf(App);
        Save(kept, "1/old.sav");
        Save(kept, "2/shut/older.sav");
        using var shut = DiskOfTheTest.Shut(At(kept, "2/shut"));

        var listed = await ListAsync();

        Assert.Equal([(false, false), (true, true)], listed.Select(written => (written.IsPutAside, written.IsUnknown)));
        Assert.Equal(["slot.sav"], Files(listed[0]));
        Assert.Empty(listed[1].Entries);
        Assert.DoesNotContain(_workspace.Log.Lines, line => line.Message.Contains("shut", StringComparison.Ordinal));
    }

    // A large file among others that were put aside may be data of another build; one by itself is the
    // player's.
    [Fact]
    public async Task ALargeFileThatNoManifestNamesIsTakenOnlyWherePutAsideByItself()
    {
        Install(Depot1().AddFile("data/pack.dat", 10));
        var kept = _workspace.Folders.KeptOf(App);
        WriteBytes(kept, "1/saves/deep/slot.sav", new byte[Mebibyte + 1]);
        WriteBytes(kept, "2/old/world.pak", new byte[Mebibyte + 1]);
        WriteBytes(kept, "2/old/small.sav", new byte[Mebibyte]);
        WriteBytes(kept, "2/old/engine.dll", new byte[Mebibyte + 1]);

        var written = Assert.Single(await ListAsync());

        Assert.Equal(["1/saves/deep/slot.sav", "2/old/small.sav"], Files(written).Order(StringComparer.Ordinal));
        Assert.Equal(1, written.LargeFilesChanged);
    }

    [Fact]
    public async Task NothingPutAsideIsTakenWhereTheManifestsCannotBeRead()
    {
        Install(Depot1().AddFile("data/pack.dat", 10));
        File.WriteAllText(
            Path.Combine(_workspace.Folders.InstalledManifestsOf(App), DownloadFolder.ManifestNameOf(Depot1().Version(App))),
            "no manifest");
        Save(_workspace.Folders.KeptOf(App), "1/profile.dat");

        var written = Assert.Single(await ListAsync());

        Assert.Equal((true, false, 0), (written.IsUnknown, written.IsPutAside, written.Entries.Count));
    }

    [Fact]
    public async Task OneTitleAloneIsListed()
    {
        Install(Depot1().AddFile("data/pack.dat", 10));
        var second = new AppManifest(
            App + 10, "Orchard Extra", SteamFolder, 1, "english", false, Came, 1,
            [new AppManifestDepot(Depot + 10, Manifest, 1)]);
        Write(_workspace.Folders.SteamApps, Path.GetFileName(_workspace.Folders.AppManifestOf(App + 10)), AppManifestText.Write(second));
        var extra = new SyntheticDepot(Depot + 10, Manifest).AddFile("extra/pack.dat", 10);
        var manifests = _workspace.Folders.InstalledManifestsOf(App + 10);
        Directory.CreateDirectory(manifests);
        File.WriteAllBytes(
            Path.Combine(manifests, DownloadFolder.ManifestNameOf(extra.Version(App + 10))),
            ManifestFileFormat.Write(extra.Manifest()));
        extra.WriteTo(_workspace.Game);
        Save(_workspace.Game, "slot.sav");
        Save(_workspace.AddAddedTitle(), "slot.sav");
        var manager = _workspace.Manager();

        var all = await manager.ListWrittenAsync(null, Token);
        var steam = await manager.ListWrittenAsync(TitleId.Steam(App + 10), Token);
        var added = await manager.ListWrittenAsync(TitleId.Local("lantern"), Token);

        Assert.Equal(2, all.Count);
        Assert.Equal(TitleId.Steam(App), all.Single(written => written.Folder == _workspace.Game).Title);
        var asked = Assert.Single(steam);
        Assert.Equal((TitleId.Steam(App + 10), "slot.sav"), (asked.Title, Assert.Single(Files(asked))));
        Assert.Equal(TitleId.Local("lantern"), Assert.Single(added).Title);
        Assert.Empty(await manager.ListWrittenAsync(TitleId.Local("harbor"), Token));
        Assert.Empty(await manager.ListWrittenAsync(TitleId.Steam(App + 1), Token));
    }

    [Fact]
    public async Task TheListChangesNothingAndStopsWhenItIsCancelled()
    {
        Install(Depot1().AddFile("profile.dat", 100));
        Change("profile.dat", s_later);
        Save(_workspace.AddAddedTitle(), "game/saves/slot.sav");
        var before = Snapshot();
        var manager = _workspace.Manager();

        Assert.Equal(2, (await manager.ListWrittenAsync(null, Token)).Count);

        Assert.Equal(before, Snapshot());
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => manager.ListWrittenAsync(null, cancelled.Token));
    }

    [Fact]
    public async Task TheLogNamesNothing()
    {
        Install(Depot1().AddFile("data/pack.dat", 10));
        File.WriteAllText(
            Path.Combine(_workspace.Folders.InstalledManifestsOf(App), DownloadFolder.ManifestNameOf(Depot1().Version(App))),
            "no manifest");
        Write(_workspace.Folders.DownloadOf(App), DownloadFolder.RecordName, "no record");
        Save(_workspace.AddAddedTitle(), "slot.sav");

        await ListAsync();

        var log = new StringBuilder();
        foreach (var line in _workspace.Log.Lines)
        {
            log.AppendLine(line.Message);
        }

        Assert.All(
            (string[])["Orchard", "Lantern", "lantern", "slot", "pack", _workspace.Container, "4100000100"],
            name => Assert.DoesNotContain(name, log.ToString(), StringComparison.Ordinal));
    }

    private static SyntheticDepot Depot1() => new(Depot, Manifest);

    // A file that the player or a game wrote after the title came.
    private static void Save(string root, string relative) => Date(Write(root, relative), s_later);

    private static void WriteBytes(string root, string relative, byte[] content)
    {
        var path = At(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        Date(path, s_later);
    }

    private static IEnumerable<string> Files(WrittenFiles written) =>
        written.Entries.Where(entry => entry.Kind == PrefixEntryKind.File).Select(entry => entry.Path);

    private void Install(params SyntheticDepot[] depots) => _workspace.InstallDepots(depots);

    // Changes the first byte of a file of the Steam title and gives it a time.
    private void Change(string relative, DateTimeOffset time)
    {
        var path = At(_workspace.Game, relative);
        var content = File.ReadAllBytes(path);
        content[0] ^= 1;
        File.WriteAllBytes(path, content);
        Date(path, time);
    }

    private Task<IReadOnlyList<WrittenFiles>> ListAsync() => _workspace.Manager().ListWrittenAsync(null, Token);

    // Every file and folder of the container with its content and its time.
    private List<(string Path, DateTime Written, string Hash)> Snapshot() =>
        [.. Directory.EnumerateFileSystemEntries(_workspace.Container, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(path => (
                path,
                File.GetLastWriteTimeUtc(path),
                File.Exists(path) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) : string.Empty))];
}
