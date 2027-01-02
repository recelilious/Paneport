// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Prefixes;
using Paneport.Core.Saves;
using Paneport.Core.Tests.Files;
using Paneport.Core.Tests.Library;
using Paneport.Core.Texts;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Saves;

// S8.5.30: the export of what the games wrote into their own folders (docs/design/save-export.md sections
// 9.2 and 9.3). A small list over real files stands in for the file manager's, whose rules have tests of
// their own; one test runs the exporter over the file manager itself.
public sealed class SaveExporterTitlesTests : IDisposable
{
    private const string Stamp = "20261115T120000Z";

    private readonly SaveWorkspace _workspace = new();
    private readonly Listed _listed = new();
    private readonly FakeSteamLibrary _steam = new();
    private readonly Downloads _downloads = new();

    public SaveExporterTitlesTests() => _steam.OnHold = _downloads.HoldAsync;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task EachTitleWithSomethingToCopyGetsAFolderUnderItsName()
    {
        _workspace.AddUserFiles("shared");
        var lantern = AddGame("local-lantern", "Lantern", "saves/one/slot.sav", "settings.ini");
        AddGame("steam-4100000100", "Orchard Game", "profile.dat");
        _listed.Games.Add(new WrittenFiles(
            TitleId.Local("pond"), "Pond", lantern, [new PrefixEntry("away", PrefixEntryKind.Symlink)]));
        using var exporter = Exporter();

        var result = await exporter.ExportAsync(null, null, Token);

        Assert.Equal(
            [("shared", "shared-" + Stamp), ("Lantern", "Lantern-" + Stamp), ("Orchard Game", "Orchard Game-" + Stamp)],
            result.Exports.Select(export => (export.SourceName, export.FolderName)));
        Assert.Equal((SaveWorkspace.UserFileCount + 3, 0), (result.Files, result.SkippedLinks));
        Assert.Equal(
            SaveWorkspace.Describe(lantern),
            SaveWorkspace.Describe(Path.Combine(_workspace.SavesFolder, "Lantern-" + Stamp)));
        Assert.Empty(result.UnknownTitles);
        Assert.Equal(0, result.LargeFilesLeft);
        Assert.Empty(_workspace.StagingEntries());
    }

    [Fact]
    public async Task TheOriginalsStayAsTheyAre()
    {
        var lantern = AddGame("local-lantern", "Lantern", "saves/slot.sav");
        var before = SaveWorkspace.Describe(lantern);
        var files = new WatchedPrefixFiles();
        using var exporter = Exporter(files);

        await exporter.ExportAsync(null, null, Token);

        Assert.Equal(before, SaveWorkspace.Describe(lantern));
        Assert.DoesNotContain(files.Changes, path => path.StartsWith(lantern, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Lantern")]
    [InlineData("LANTERN")]
    public async Task TwoTitlesOfOneNameGetANumberInOneExport(string second)
    {
        AddGame("local-lantern", "Lantern", "one.sav");
        AddGame("steam-4100000100", second, "two.sav");
        Directory.CreateDirectory(Path.Combine(_workspace.SavesFolder, "Lantern-" + Stamp));
        using var exporter = Exporter();

        var result = await exporter.ExportAsync(null, null, Token);

        Assert.Equal(
            ["Lantern-" + Stamp + "-2", $"{second}-{Stamp}-3"],
            result.Exports.Select(export => export.FolderName));
        Assert.Equal(3, _workspace.SavesEntries().Count);
    }

    [Theory]
    [InlineData("forbidden")]
    [InlineData("dots")]
    [InlineData("control")]
    [InlineData("three bytes")]
    [InlineData("a pair at the cut")]
    [InlineData("a space at the cut")]
    [InlineData("a lone surrogate")]
    [InlineData("only forbidden")]
    [InlineData("a device name")]
    public async Task ANameIsMadeValidForWindowsOrGivesWayToTheIdentity(string kind)
    {
        // Built from numbers, because the tools turn escapes in source into the characters.
        var wide = new string((char)0x4E2D, 1);
        var pair = char.ConvertFromUtf32(0x1D538);
        var (name, folder) = kind switch
        {
            "forbidden" => ("A\\B/C: D*E?F\"G<H>I|J", "ABC DEFGHIJ"),
            "dots" => (" . .Hidden Game. . ", "Hidden Game"),
            "control" => ($"Lan{(char)1}tern{(char)9}", "Lantern"),
            "three bytes" => (Repeat(wide, 300), Repeat(wide, 66)),
            "a pair at the cut" => (new string('a', 198) + pair + "b", new string('a', 198)),
            "a space at the cut" => (new string('a', 199) + " b", new string('a', 199)),
            "a lone surrogate" => ($"Lan{pair[0]}tern{pair[1]}", "Lantern"),
            "only forbidden" => ("?*<>|.. ", "local-lantern"),
            _ => ("CON.x", "local-lantern"),
        };
        AddGame("local-lantern", name, "slot.sav");
        using var exporter = Exporter();

        var result = await exporter.ExportAsync(null, null, Token);

        var export = Assert.Single(result.Exports);
        Assert.Equal((name, $"{folder}-{Stamp}"), (export.SourceName, export.FolderName));
        Assert.Equal([$"{folder}-{Stamp}"], _workspace.SavesEntries());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheExportOfOneTitleHoldsItsFolderAndItsOwnWindowsFiles(bool ownFiles)
    {
        _workspace.AddUserFiles("shared");
        if (ownFiles)
        {
            _workspace.AddUserFiles("local-lantern");
        }

        AddGame("local-lantern", "Lantern", "slot.sav");
        AddGame("local-pond", "Pond", "slot.sav");
        using var exporter = Exporter();

        var result = await exporter.ExportAsync(TitleId.Local("lantern"), null, Token);

        Assert.Equal(TitleId.Local("lantern"), _listed.Asked);
        Assert.Equal(
            ownFiles ? [("local-lantern", false), ("Lantern", true)] : [("Lantern", true)],
            result.Exports.Select(export => (export.SourceName, export.IsTitleFolder)));
    }

    // Wine makes a user folder in every prefix. One without a file is no folder of saves, and in the export of
    // one title it would read as if the title's saves had been exported.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task AUserFolderWithoutAFileIsNoSourceOfOneTitle(bool oneTitle, bool gameFiles)
    {
        Directory.CreateDirectory(Path.Combine(_workspace.UserFolderOf("local-lantern"), "Saved Games"));
        if (gameFiles)
        {
            AddGame("local-lantern", "Lantern", "slot.sav");
        }

        using var exporter = Exporter();

        var result = await exporter.ExportAsync(oneTitle ? TitleId.Local("lantern") : null, null, Token);

        string[] sources = (oneTitle, gameFiles) switch
        {
            (true, true) => ["Lantern"],
            (true, false) => [],
            (false, true) => ["local-lantern", "Lantern"],
            _ => ["local-lantern"],
        };
        Assert.Equal(sources, result.Exports.Select(export => export.SourceName));
        Assert.Equal(sources.Length, _workspace.SavesEntries().Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatCouldNotBeToldApartAndWhatStayedIsInTheResult(bool somethingToCopy)
    {
        if (somethingToCopy)
        {
            AddGame("local-lantern", "Lantern", "slot.sav");
        }

        var nowhere = Path.Combine(_workspace.Container, "nowhere");
        _listed.Games.AddRange(
        [
            new WrittenFiles(TitleId.Local("pond"), "Pond", nowhere, []) { IsUnknown = true },
            new WrittenFiles(TitleId.Steam(4100000100), "Orchard", nowhere, []) { LargeFilesChanged = 2 },
            new WrittenFiles(TitleId.Steam(4100000200), "Pond", nowhere, []) { IsUnknown = true },
            new WrittenFiles(TitleId.Steam(4100000300), "Mill", nowhere, []) { LargeFilesChanged = 1 },
        ]);
        using var exporter = Exporter();

        var result = await exporter.ExportAsync(null, null, Token);

        Assert.Equal(["Pond"], result.UnknownTitles);

        // One of them is from Steam, and the Files page shares nothing that may be Steam's.
        Assert.False(result.UnknownCanBeShared);
        Assert.Equal(3, result.LargeFilesLeft);
        Assert.Equal(somethingToCopy ? 1 : 0, result.Exports.Count);
        Assert.Equal(somethingToCopy, Directory.Exists(_workspace.SavesFolder));
        var line = Assert.Single(_workspace.Log.Lines);
        Assert.Contains("titles not told apart 1, large files left out 3", line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Pond", line.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task TheFilesPageCanShareOnlyWhereEveryUnreadGameWasAdded(bool steamToo, bool shareable)
    {
        var nowhere = Path.Combine(_workspace.Container, "nowhere");
        _listed.Games.Add(new WrittenFiles(TitleId.Local("pond"), "Pond", nowhere, []) { IsUnknown = true });
        _listed.Games.Add(new WrittenFiles(TitleId.Local("mill"), "Mill", nowhere, []) { IsUnknown = true });
        if (steamToo)
        {
            _listed.Games.Add(new WrittenFiles(TitleId.Steam(4100000100), "Orchard", nowhere, []) { IsUnknown = true });
        }

        // The same answer where there is something to copy and where there is nothing.
        using var exporter = Exporter();
        var without = await exporter.ExportAsync(null, null, Token);
        AddGame("local-lantern", "Lantern", "slot.sav");
        var with = await exporter.ExportAsync(null, null, Token);

        Assert.Equal((shareable, 0), (without.UnknownCanBeShared, without.Exports.Count));
        Assert.Equal((shareable, 1), (with.UnknownCanBeShared, with.Exports.Count));
    }

    // The export of one title leaves less besides its copy: a game is removed where the device is full.
    [Theory]
    [InlineData(false, 256)]
    [InlineData(true, 16)]
    public async Task TheFilesOfTheTitlesCountForTheFreeSpace(bool oneTitle, int margin)
    {
        _workspace.AddUserFiles(oneTitle ? "local-lantern" : "shared");
        var lantern = AddGame("local-lantern", "Lantern", "slot.sav");
        var prefix = SaveWorkspace.SizeOf(_workspace.UserFolderOf(oneTitle ? "local-lantern" : "shared"));
        var title = oneTitle ? TitleId.Local("lantern") : null;
        _workspace.FreeBytes = prefix + SaveWorkspace.SizeOf(lantern) + margin * 1024L * 1024 - 1;
        using var exporter = Exporter();

        var refused = await Assert.ThrowsAsync<SaveExportException>(() => exporter.ExportAsync(title, null, Token));

        Assert.Equal(SaveTexts.NotEnoughSpace, refused.Message);
        Assert.Empty(_workspace.SavesEntries());
        _workspace.FreeBytes++;
        Assert.Equal(2, (await exporter.ExportAsync(title, null, Token)).Exports.Count);
    }

    [Theory]
    [InlineData("success")]
    [InlineData("the list fails")]
    [InlineData("a copy fails")]
    [InlineData("no space")]
    [InlineData("cancelled")]
    public async Task TheDownloadsWaitFromTheListToTheLastFile(string end)
    {
        _workspace.AddUserFiles("shared");
        AddGame("local-lantern", "Lantern", "one.sav", "two.sav");
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var held = new List<int>();
        _listed.OnList = () =>
        {
            held.Add(_downloads.Held);
            if (end == "the list fails")
            {
                throw new IOException("The titles could not be listed.");
            }
        };
        var files = new WatchedPrefixFiles(beforeCopyOf: path =>
        {
            held.Add(_downloads.Held);
            if (path.EndsWith("two.sav", StringComparison.Ordinal))
            {
                if (end == "a copy fails")
                {
                    throw new IOException("A file could not be copied.");
                }

                if (end == "cancelled")
                {
                    cancel.Cancel();
                }
            }
        });
        if (end == "no space")
        {
            _workspace.FreeBytes = 0;
        }

        using var exporter = Exporter(files);

        var failure = await Record.ExceptionAsync(() => exporter.ExportAsync(null, null, cancel.Token));

        Assert.Equal(
            end switch
            {
                "success" => null,
                "cancelled" => typeof(OperationCanceledException),
                _ => typeof(SaveExportException),
            },
            failure is OperationCanceledException ? typeof(OperationCanceledException) : failure?.GetType());
        Assert.Equal((1, 0), (_downloads.Taken, _downloads.Held));
        Assert.Equal(DownloadTexts.WaitingForExport, _downloads.Reason);
        Assert.NotEmpty(held);
        Assert.All(held, count => Assert.Equal(1, count));
        if (end == "success")
        {
            Assert.Equal(1 + SaveWorkspace.UserFileCount + 2, held.Count);
        }
    }

    [Fact]
    public async Task AnExportThatWaitsForARemovalDoesNotHoldTheDownloads()
    {
        AddGame("local-lantern", "Lantern", "slot.sav");
        using var gate = new FileWorkGate();
        using var exporter = Exporter(work: gate);
        var removal = gate.TryKeepOut();

        var export = exporter.ExportAsync(null, null, Token);

        Assert.False(export.IsCompleted);
        Assert.Equal(0, _downloads.Taken);

        removal!.Dispose();
        Assert.Single((await export).Exports);
        Assert.Equal((1, 0), (_downloads.Taken, _downloads.Held));
        Assert.False(gate.IsRead);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheScreenStaysOnWhileAnExportRuns(bool fails)
    {
        AddGame("local-lantern", "Lantern", "slot.sav");
        using var awake = new ImportWorkspace.RecordingHold();
        var held = new List<int>();
        var files = new WatchedPrefixFiles(beforeCopy: _ =>
        {
            held.Add(awake.Held);
            if (fails)
            {
                throw new IOException("A file could not be copied.");
            }
        });
        using var exporter = Exporter(files, awake: awake);

        var failure = await Record.ExceptionAsync(() => exporter.ExportAsync(null, null, Token));

        Assert.Equal(fails, failure is SaveExportException);
        Assert.Equal([1], held);
        Assert.Equal((1, 0), (awake.Taken, awake.Held));
    }

    [Fact]
    public async Task ACancelWhileTheDownloadsStopEndsTheExport()
    {
        AddGame("local-lantern", "Lantern", "slot.sav");
        using var gate = new FileWorkGate();
        using var awake = new ImportWorkspace.RecordingHold();
        var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _steam.OnHold = async (_, token) =>
        {
            stopping.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException("The downloads never stop here.");
        };
        using var exporter = Exporter(work: gate, awake: awake);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var export = exporter.ExportAsync(null, null, cancel.Token);
        await stopping.Task;
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => export);
        Assert.Equal(0, awake.Held);
        Assert.False(gate.IsRead);
        Assert.Empty(_workspace.SavesEntries());
        Assert.Null(_listed.Asked);
        Assert.Equal(0, _listed.Lists);
    }

    // The two parts together: the file manager says what the games wrote, and the export copies it.
    [Fact]
    public async Task TheFilesThatTheFileManagerListsAreExported()
    {
        using var workspace = new FileWorkspace();
        workspace.InstallDepots(new SyntheticDepot(FileWorkspace.Depot, FileWorkspace.Manifest)
            .AddFile("data/pack.dat", 100)
            .AddFile("settings.ini", 100));
        FileWorkspace.Write(workspace.Game, "settings.ini", "volume=7");
        FileWorkspace.Write(workspace.Game, "saves/slot.sav", "a save");
        var folder = workspace.AddAddedTitle();
        FileWorkspace.Date(FileWorkspace.Write(folder, "game/saves/file1.save", "another"), FileWorkspace.Came.AddHours(1));
        using var manager = workspace.Manager();
        using var exporter = new SaveExporter(
            workspace.Container, new PhysicalPrefixFiles(), _ => long.MaxValue / 2, _workspace.Clock, workspace.Log,
            work: workspace.Gate, written: manager, downloads: _steam);

        var result = await exporter.ExportAsync(null, null, Token);

        Assert.Equal(
            ["Lantern-" + Stamp, "Orchard-" + Stamp],
            result.Exports.Select(export => export.FolderName));
        var saves = FileWorkspace.Describe(Path.Combine(workspace.Exported, "Orchard-" + Stamp));
        Assert.Equal(["saves/", "saves/slot.sav", "settings.ini"], saves.Select(line => line.Split(' ')[0]));
        Assert.Equal(
            ["game/", "game/saves/", "game/saves/file1.save"],
            FileWorkspace.Describe(Path.Combine(workspace.Exported, "Lantern-" + Stamp)).Select(line => line.Split(' ')[0]));
    }

    // The export before a removal is that of one title, and what was put aside may be all that it has.
    [Theory]
    [InlineData(false, "kept")]
    [InlineData(true, "kept-2")]
    public async Task WhatWasPutAsideGoesIntoAFolderOfItsOwn(bool gameHasOne, string name)
    {
        using var workspace = new FileWorkspace();
        workspace.InstallDepots(new SyntheticDepot(FileWorkspace.Depot, FileWorkspace.Manifest)
            .AddFile("save/profile.dat", 100));
        var kept = workspace.Folders.KeptOf(FileWorkspace.App);
        FileWorkspace.Write(kept, "1/save/profile.dat", "first");
        FileWorkspace.Write(kept, "2/save/profile.dat", "second");
        if (gameHasOne)
        {
            FileWorkspace.Write(workspace.Game, "Kept/slot.sav", "a save");
        }

        using var manager = workspace.Manager();
        using var exporter = new SaveExporter(
            workspace.Container, new PhysicalPrefixFiles(), _ => long.MaxValue / 2, _workspace.Clock, workspace.Log,
            work: workspace.Gate, written: manager, downloads: _steam);

        var result = await exporter.ExportAsync(TitleId.Steam(FileWorkspace.App), null, Token);

        var export = Assert.Single(result.Exports);
        Assert.Equal(("Orchard-" + Stamp, true, gameHasOne ? 3 : 2), (export.FolderName, export.IsTitleFolder, export.Files));
        string[] own = gameHasOne ? ["Kept/", "Kept/slot.sav"] : [];
        Assert.Equal(
            [.. own, $"{name}/", $"{name}/1/", $"{name}/1/save/", $"{name}/1/save/profile.dat", $"{name}/2/", $"{name}/2/save/", $"{name}/2/save/profile.dat"],
            FileWorkspace.Describe(Path.Combine(workspace.Exported, export.FolderName)).Select(line => line.Split(' ')[0]));
        Assert.Equal("first", File.ReadAllText(Path.Combine(workspace.Exported, export.FolderName, name, "1", "save", "profile.dat")));
        Assert.Equal("second", File.ReadAllText(FileWorkspace.At(kept, "2/save/profile.dat")));
    }

    // Nothing else tells the player that it is there.
    [Fact]
    public async Task ALargeFileAmongOthersThatWerePutAsideStaysAndIsCounted()
    {
        using var workspace = new FileWorkspace();
        workspace.InstallDepots(new SyntheticDepot(FileWorkspace.Depot, FileWorkspace.Manifest)
            .AddFile("save/profile.dat", 100));
        var kept = workspace.Folders.KeptOf(FileWorkspace.App);
        FileWorkspace.Write(kept, "1/old/slot.sav", "a save");
        await File.WriteAllBytesAsync(FileWorkspace.At(kept, "1/old/world.pak"), new byte[(1024 * 1024) + 1], Token);
        using var manager = workspace.Manager();
        using var exporter = new SaveExporter(
            workspace.Container, new PhysicalPrefixFiles(), _ => long.MaxValue / 2, _workspace.Clock, workspace.Log,
            work: workspace.Gate, written: manager, downloads: _steam);

        var result = await exporter.ExportAsync(TitleId.Steam(FileWorkspace.App), null, Token);

        Assert.Equal((1, 1), (Assert.Single(result.Exports).Files, result.LargeFilesLeft));
        Assert.True(File.Exists(FileWorkspace.At(kept, "1/old/world.pak")));
    }

    private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));

    private SaveExporter Exporter(IPrefixFiles? files = null, FileWorkGate? work = null, ICopyHold? awake = null) =>
        _workspace.Exporter(files, work: work, written: _listed, downloads: _steam, copyHold: awake);

    // A title's folder with these files, all of which the list gives.
    private string AddGame(string id, string name, params string[] files)
    {
        var folder = Path.Combine(_workspace.Container, "library", "games-of-the-test", id);
        foreach (var file in files)
        {
            var path = Path.Combine(folder, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, id + " " + file);
        }

        _listed.Games.Add(new WrittenFiles(TitleId.Parse(id), name, folder, new PhysicalPrefixFiles().List(folder)));
        return folder;
    }

    // What the file manager would list.
    private sealed class Listed : IWrittenFiles
    {
        public List<WrittenFiles> Games { get; } = [];

        public Action? OnList { get; set; }

        public TitleId? Asked { get; private set; }

        public int Lists { get; private set; }

        public Task<IReadOnlyList<WrittenFiles>> ListWrittenAsync(TitleId? title, CancellationToken cancellationToken)
        {
            Lists++;
            Asked = title;
            OnList?.Invoke();
            return Task.FromResult<IReadOnlyList<WrittenFiles>>(
                [.. Games.Where(game => title is null || game.Title == title)]);
        }
    }

    // The holds of the downloads.
    private sealed class Downloads
    {
        public int Taken { get; private set; }

        public int Held { get; private set; }

        public string? Reason { get; private set; }

        public Task<IAsyncDisposable> HoldAsync(string reason, CancellationToken cancellationToken)
        {
            Reason = reason;
            Taken++;
            Held++;
            return Task.FromResult<IAsyncDisposable>(new Hold(this));
        }

        private sealed class Hold(Downloads downloads) : IAsyncDisposable
        {
            public ValueTask DisposeAsync()
            {
                downloads.Held--;
                return ValueTask.CompletedTask;
            }
        }
    }
}
