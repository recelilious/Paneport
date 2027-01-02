// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Controls;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Library;

// S6.5.1 and S6.5.3: import, the local title's device entry, the launch path that follows and
// removal, over a temporary container with the real file system.
public sealed class GameImporterTests : IDisposable
{
    private readonly ImportWorkspace _workspace = new();

    public void Dispose() => _workspace.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AFolderInTheImportFolderIsMovedAndClassified()
    {
        var source = _workspace.InImport("Orchard Demo", "clean");
        var marks = _workspace.LibraryMarks;

        var candidate = await _workspace.Importer.InspectAsync(source, Token);
        var id = await _workspace.Importer.ImportAsync(candidate, "game.exe", candidate.SuggestedName, null, Token);

        // The library is marked again for the files that arrived (C-0004 section 4).
        Assert.True(_workspace.LibraryMarks > marks);
        Assert.True(candidate.Moves);
        Assert.Equal("local-orchard-demo", id.ToString());
        Assert.False(Directory.Exists(source));
        Assert.True(File.Exists(Path.Combine(_workspace.Importer.InstallFolderOf(id), "game.exe")));

        var entry = (await _workspace.Compat.Device.LoadAsync(id, Token)).Entry!;
        Assert.Equal("Orchard Demo", entry.Name);
        Assert.Equal("game.exe", entry.Executable!.Path);
        Assert.Equal(TitleArchitecture.X64, entry.Architecture);
        Assert.Equal(CegStatus.Unknown, entry.Drm!.Ceg);
        Assert.False(entry.Drm.SteamApi);
        Assert.Equal(
            Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(
                Path.Combine(_workspace.Importer.InstallFolderOf(id), "game.exe")))),
            Assert.Single(entry.Id.ExeSha256!));
        Assert.True(_workspace.Marks.IsExcluded(_workspace.Storage.PathOf(StorageLayout.Library)));
    }

    [Fact]
    public async Task AFolderFromElsewhereIsCopiedAndLeftWhereItIs()
    {
        var source = _workspace.Outside("Lantern", "clean");
        var reports = new List<ImportProgress>();
        var candidate = await _workspace.Importer.InspectAsync(source, Token);
        var marks = _workspace.LibraryMarks;

        var id = await _workspace.Importer.ImportAsync(
            candidate, "game.exe", "Lantern", new InlineProgress(reports.Add), Token);

        Assert.True(_workspace.LibraryMarks > marks);
        Assert.False(candidate.Moves);
        Assert.True(File.Exists(Path.Combine(source, "game.exe")));
        Assert.Equal(
            Directory.GetFiles(source, "*", SearchOption.AllDirectories).Length,
            Directory.GetFiles(_workspace.Importer.InstallFolderOf(id), "*", SearchOption.AllDirectories).Length);
        Assert.Equal(candidate.TotalBytes, reports[^1].CopiedBytes);
        Assert.Empty(_workspace.Staging());
    }

    // A game may expect a folder that it came with, such as one for its saves. The move, which keeps
    // them by itself, is the control.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEmptyFolderOfTheGameComesAlong(bool moved)
    {
        var source = moved ? _workspace.InImport("Lantern", "clean") : _workspace.Outside("Lantern", "clean");
        Directory.CreateDirectory(Path.Combine(source, "Save"));
        Directory.CreateDirectory(Path.Combine(source, "user", "slots"));
        var candidate = await _workspace.Importer.InspectAsync(source, Token);
        Assert.Equal(moved, candidate.Moves);

        var id = await _workspace.Importer.ImportAsync(candidate, "game.exe", "Lantern", null, Token);

        var installed = _workspace.Importer.InstallFolderOf(id);
        Assert.True(Directory.Exists(Path.Combine(installed, "Save")));
        Assert.True(Directory.Exists(Path.Combine(installed, "user", "slots")));
    }

    [Fact]
    public async Task AFolderWithALinkIsCopiedWithoutIt()
    {
        var elsewhere = _workspace.Outside("steam", "steam-api-file");
        var source = _workspace.InImport("Linked", "clean");
        ImportWorkspace.LinkFolder(Path.Combine(source, "redist"), elsewhere);

        var candidate = await _workspace.Importer.InspectAsync(source, Token);
        var id = await _workspace.Importer.ImportAsync(candidate, "game.exe", "Linked", null, Token);

        Assert.False(candidate.Moves);
        var installed = _workspace.Importer.InstallFolderOf(id);
        Assert.False(Directory.Exists(Path.Combine(installed, "redist")));
        Assert.All(
            new DirectoryInfo(installed).EnumerateFileSystemInfos(),
            entry => Assert.Equal((FileAttributes)0, entry.Attributes & FileAttributes.ReparsePoint));
        Assert.True(Directory.Exists(source));
    }

    [Fact]
    public async Task ALinkAddedAfterTheLookStillKeepsItOutOfTheLibrary()
    {
        var source = _workspace.InImport("Linked", "clean");
        var candidate = await _workspace.Importer.InspectAsync(source, Token);
        ImportWorkspace.LinkFolder(Path.Combine(source, "redist"), _workspace.Outside("steam", "steam-api-file"));

        var id = await _workspace.Importer.ImportAsync(candidate, "game.exe", "Linked", null, Token);

        Assert.True(candidate.Moves);
        Assert.False(Directory.Exists(Path.Combine(_workspace.Importer.InstallFolderOf(id), "redist")));
    }

    [Fact]
    public async Task ACancelledCopyLeavesNothingBehind()
    {
        var source = _workspace.Outside("Lantern", "clean");
        var candidate = await _workspace.Importer.InspectAsync(source, Token);
        using var cancel = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _workspace.Importer.ImportAsync(
            candidate, "game.exe", "Lantern", new InlineProgress(_ => cancel.Cancel()), cancel.Token));

        Assert.Empty(_workspace.Staging());
        Assert.Empty(_workspace.Installed());
        Assert.Empty(await _workspace.Compat.Device.LoadAllAsync(Token));
        Assert.True(File.Exists(Path.Combine(source, "game.exe")));
    }

    [Theory]
    [InlineData("done")]
    [InlineData("cancelled")]
    [InlineData("failed")]
    public async Task ACopyIsHeldFromItsFirstByteToItsEndHoweverItEnds(string how)
    {
        var candidate = await _workspace.Importer.InspectAsync(_workspace.Outside("Lantern", "clean"), Token);
        Assert.Equal(0, _workspace.Hold.Taken);
        using var cancel = new CancellationTokenSource();
        var heldWhileCopying = 0;
        var import = _workspace.Importer.ImportAsync(
            candidate,
            "game.exe",
            "Lantern",
            new InlineProgress(_ =>
            {
                heldWhileCopying = _workspace.Hold.Held;
                switch (how)
                {
                    case "cancelled":
                        cancel.Cancel();
                        break;
                    case "failed":
                        throw new IOException("The disk is full.");
                }
            }),
            cancel.Token);

        switch (how)
        {
            case "cancelled":
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => import);
                break;
            case "failed":
                await Assert.ThrowsAsync<ImportException>(() => import);
                break;
            default:
                await import;
                break;
        }

        Assert.Equal(1, heldWhileCopying);
        Assert.Equal((1, 0), (_workspace.Hold.Taken, _workspace.Hold.Held));
        Assert.Equal(how == "done" ? 1 : 0, _workspace.Installed().Length);
        Assert.Empty(_workspace.Staging());
    }

    [Fact]
    public async Task AMoveTakesNoHold()
    {
        await _workspace.ImportAsync("Orchard", "clean");

        Assert.Equal(0, _workspace.Hold.Taken);
    }

    [Fact]
    public async Task TooLittleSpaceStopsACopyBeforeItStartsAndNeverAMove()
    {
        _workspace.FreeBytes = 10;
        var copy = await _workspace.Importer.InspectAsync(_workspace.Outside("Lantern", "clean"), Token);
        var move = await _workspace.Importer.InspectAsync(_workspace.InImport("Orchard", "clean"), Token);

        Assert.True(copy.LacksSpace);
        Assert.False(move.LacksSpace);
        await Assert.ThrowsAsync<ImportException>(
            () => _workspace.Importer.ImportAsync(copy, "game.exe", "Lantern", null, Token));
        await _workspace.Importer.ImportAsync(move, "game.exe", "Orchard", null, Token);
    }

    // An app that iOS ended during a copy ran no cleanup. What it left filled the disk, and the look
    // then found too little space for the import that would have deleted it.
    [Fact]
    public async Task ALookDeletesAnInterruptedCopyBeforeItMeasuresTheFreeSpace()
    {
        var leftover = _workspace.LeaveInterruptedCopy("lantern");
        _workspace.FreeSpace = () => Directory.Exists(leftover) ? 10 : long.MaxValue / 2;

        var candidate = await _workspace.Importer.InspectAsync(_workspace.Outside("Lantern", "clean"), Token);

        Assert.False(candidate.LacksSpace);
        Assert.Empty(_workspace.Staging());
        var id = await _workspace.Importer.ImportAsync(candidate, "game.exe", "Lantern", null, Token);
        Assert.Equal("local-lantern", id.ToString());
    }

    [Fact]
    public async Task AnInterruptedCopyNeverShowsAsATitleAndTheSweepDeletesIt()
    {
        var kept = await _workspace.ImportAsync("Orchard", "clean");
        _workspace.LeaveInterruptedCopy("lantern");
        Assert.Equal(kept, Assert.Single(await _workspace.Library.GetTitlesAsync(Token)).Id);

        await _workspace.Importer.SweepAsync(Token);

        Assert.Empty(_workspace.Staging());
        Assert.Equal(kept, Assert.Single(await _workspace.Library.GetTitlesAsync(Token)).Id);
        Assert.True(File.Exists(Path.Combine(_workspace.Importer.InstallFolderOf(kept), "game.exe")));
    }

    // The app can also end after the device entry was saved and before the copy took its place. The first
    // list of the next run does not wait for the sweep, so it leaves the entry out by itself.
    [Fact]
    public async Task TheSweepDeletesTheEntryOfACopyThatNeverTookItsPlace()
    {
        var kept = await _workspace.ImportAsync("Orchard", "clean");
        var entry = (await _workspace.Device.LoadAsync(kept, Token)).Entry!;
        _workspace.LeaveInterruptedCopy("lantern");
        await _workspace.Device.SaveAsync(entry with { Id = entry.Id with { Slug = "lantern" }, Name = "Lantern" }, Token);
        Assert.Equal(kept, Assert.Single(await _workspace.Library.GetTitlesAsync(Token)).Id);

        // A folder left beside a title that has its files says nothing about the title.
        _workspace.LeaveInterruptedCopy("orchard");
        await _workspace.Importer.SweepAsync(Token);

        Assert.Empty(_workspace.Staging());
        Assert.Equal(TitleEntryStatus.Missing, (await _workspace.Device.LoadAsync(TitleId.Local("lantern"), Token)).Status);
        var title = Assert.Single(await _workspace.Library.GetTitlesAsync(Token));
        Assert.Equal((kept, InstallState.Installed), (title.Id, title.InstallState));
    }

    [Fact]
    public async Task ALookThatIsRefusedDeletesAnInterruptedCopyToo()
    {
        _workspace.LeaveInterruptedCopy("lantern");

        await Assert.ThrowsAsync<ImportException>(
            () => _workspace.Importer.InspectAsync(Path.Combine(_workspace.Root, "gone"), Token));

        Assert.Empty(_workspace.Staging());
    }

    // A move makes no staging folder, so its entry stays for the user to remove.
    [Fact]
    public async Task AnEntryWithoutFilesOrLeftoverStaysInTheLibraryUntilItIsRemoved()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        Directory.Delete(_workspace.Importer.InstallFolderOf(id), recursive: true);

        await _workspace.Importer.SweepAsync(Token);

        var title = Assert.Single(await _workspace.Library.GetTitlesAsync(Token));
        Assert.Equal((id, InstallState.NotInstalled), (title.Id, title.InstallState));
        await _workspace.Importer.RemoveAsync(id, Token);
        Assert.Empty(await _workspace.Library.GetTitlesAsync(Token));
    }

    [Fact]
    public async Task TheSweepWaitsForACopyThatRuns()
    {
        var candidate = await _workspace.Importer.InspectAsync(_workspace.Outside("Lantern", "clean"), Token);
        Task? sweep = null;
        var id = await _workspace.Importer.ImportAsync(
            candidate, "game.exe", "Lantern", new InlineProgress(_ => sweep ??= _workspace.Importer.SweepAsync(Token)), Token);

        await sweep!;

        Assert.True(File.Exists(Path.Combine(_workspace.Importer.InstallFolderOf(id), "game.exe")));
    }

    // docs/design/receiving.md section 8: the sheet offers to unpack these.
    [Fact]
    public void TheZipsOfTheImportFolderAreListedByName()
    {
        var folder = _workspace.Importer.ImportFolder;
        Assert.Empty(_workspace.Importer.ImportableZips());
        foreach (var name in new[] { "meadow.ZIP", "Lantern.zip", ".hidden.zip", "notes.txt", "pack.7z" })
        {
            File.WriteAllBytes(Path.Combine(folder, name), []);
        }

        Directory.CreateDirectory(Path.Combine(folder, "folder.zip"));

        Assert.Equal(
            [Path.Combine(folder, "Lantern.zip"), Path.Combine(folder, "meadow.ZIP")],
            _workspace.Importer.ImportableZips());

        Directory.Delete(folder, recursive: true);
        Assert.Empty(_workspace.Importer.ImportableZips());
    }

    [Fact]
    public async Task TheImportFolderItselfAndFoldersWithoutAProgramAreRefused()
    {
        var empty = Path.Combine(_workspace.Importer.ImportFolder, "notes");
        Directory.CreateDirectory(empty);
        File.WriteAllText(Path.Combine(empty, "a.txt"), "a");

        foreach (var folder in new[]
        {
            empty,
            _workspace.Importer.ImportFolder,
            _workspace.Root,
            _workspace.Storage.PathOf(StorageLayout.Library),
        })
        {
            await Assert.ThrowsAsync<ImportException>(() => _workspace.Importer.InspectAsync(folder, Token));
        }
    }

    [Fact]
    public async Task ProgramsAreListedShallowestFirstAndNamesGiveSlugsThatStayUnique()
    {
        var source = _workspace.InImport("Café — Demo!", "clean");
        Directory.CreateDirectory(Path.Combine(source, "tools"));
        File.Copy(Path.Combine(source, "game.exe"), Path.Combine(source, "tools", "a.exe"));
        var candidate = await _workspace.Importer.InspectAsync(source, Token);

        Assert.Equal(["game.exe", "tools/a.exe"], candidate.Programs);
        var first = await _workspace.Importer.ImportAsync(candidate, "game.exe", "Café — Demo!", null, Token);
        var again = await _workspace.Importer.InspectAsync(_workspace.Outside("x", "clean"), Token);
        var second = await _workspace.Importer.ImportAsync(again, "game.exe", "cafe demo", null, Token);

        Assert.Equal("local-cafe-demo", first.ToString());
        Assert.Equal("local-cafe-demo-2", second.ToString());
        Assert.Equal("game", GameImporter.SlugOf("—"));
        Assert.Equal(new string('a', 64), GameImporter.SlugOf(new string('a', 80)));
    }

    [Fact]
    public async Task ACleanLocalTitleStartsAtOnce()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");

        Assert.Equal(LaunchDecision.Direct, await _workspace.DecisionAsync(id));
        var title = Assert.Single(await _workspace.Library.GetTitlesAsync(Token));
        Assert.Equal((LaunchPath.Direct, false), (title.LaunchPath, title.Refused));
    }

    [Fact]
    public async Task AChangedProgramFileIsHashedAnew()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        var program = Path.Combine(_workspace.Importer.InstallFolderOf(id), "game.exe");
        await File.AppendAllTextAsync(program, "another build", Token);

        await _workspace.Importer.RefreshAsync(id, Token);

        var entry = (await _workspace.Compat.Device.LoadAsync(id, Token)).Entry!;
        Assert.Equal(
            Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(program))),
            Assert.Single(entry.Id.ExeSha256!));
        Assert.Equal(LaunchDecision.Direct, await _workspace.DecisionAsync(id));
    }

    // A user who chose the launcher of a game at the import can change to the game without copying it again.
    [Fact]
    public async Task AChangedProgramIsClassifiedAndHashedAndKeepsTheFiles()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        var file = _workspace.AddProgram(id, "bin/orchard.exe");
        await _workspace.Device.UpdateAsync(
            id,
            entry => entry! with
            {
                MemoryEstimateMiB = 700,
                Executable = new ExecutableSpec { Path = "game.exe", Arguments = ["-old"] },
            },
            Token);
        var files = Files(id);
        Assert.Equal(["game.exe", "bin/orchard.exe"], await _workspace.Importer.ProgramsOfAsync(id, Token));

        await _workspace.Importer.ChangeProgramAsync(id, "bin/orchard.exe", Token);

        var entry = (await _workspace.Device.LoadAsync(id, Token)).Entry!;
        Assert.Equal("bin/orchard.exe", entry.Executable!.Path);
        Assert.Null(entry.Executable.Arguments);
        Assert.Equal(TitleArchitecture.X86, entry.Architecture);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))), Assert.Single(entry.Id.ExeSha256!));
        Assert.Equal(LaunchDecision.Direct, await _workspace.DecisionAsync(id));

        // What the user set for the title itself stays, and so does every file.
        Assert.Equal(("Orchard", 700), (entry.Name, entry.MemoryEstimateMiB));
        Assert.Equal(files, Files(id));
    }

    [Theory]
    [InlineData("../local-meadow/game.exe")]
    [InlineData("../../library/local-orchard/game.exe")]
    [InlineData("linked/game.exe")]
    [InlineData("readme.txt")]
    [InlineData("GAME.EXE")]
    [InlineData("gone.exe")]
    [InlineData("")]
    public async Task AProgramThatIsNotInTheTitlesFolderIsRefusedAndChangesNothing(string program)
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        await _workspace.ImportAsync("Meadow", "clean");
        var folder = _workspace.Importer.InstallFolderOf(id);
        ImportWorkspace.LinkFolder(Path.Combine(folder, "linked"), _workspace.Outside("elsewhere", "clean"));
        await File.WriteAllTextAsync(Path.Combine(folder, "readme.txt"), "x", Token);

        await Assert.ThrowsAsync<ImportException>(() => _workspace.Importer.ChangeProgramAsync(id, program, Token));
        await Assert.ThrowsAsync<ImportException>(
            () => _workspace.Importer.ChangeProgramAsync(id, Path.Combine(folder, "game.exe"), Token));

        Assert.Equal("game.exe", (await _workspace.Device.LoadAsync(id, Token)).Entry!.Executable!.Path);
        Assert.Equal(LaunchDecision.Direct, await _workspace.DecisionAsync(id));
    }

    // A title whose main program is gone cannot be classified again, but another program can take its place.
    [Fact]
    public async Task AnotherProgramCanTakeThePlaceOfOneThatIsGone()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        _workspace.AddProgram(id, "orchard.exe");
        File.Delete(Path.Combine(_workspace.Importer.InstallFolderOf(id), "game.exe"));
        await Assert.ThrowsAsync<ImportException>(() => _workspace.Importer.RefreshAsync(id, Token));

        await _workspace.Importer.ChangeProgramAsync(id, "orchard.exe", Token);

        await _workspace.Importer.RefreshAsync(id, Token);
        await _workspace.Importer.RemoveAsync(id, Token);
        Assert.Empty(await _workspace.Importer.ProgramsOfAsync(id, Token));
        await Assert.ThrowsAsync<ImportException>(() => _workspace.Importer.ChangeProgramAsync(id, "orchard.exe", Token));
    }

    [Theory]
    [InlineData("steam-api-file")]
    [InlineData("steam-api-nested")]
    public async Task ATitleThatHoldsAFileOfSteamsIsRefused(string kind)
    {
        var id = await _workspace.ImportAsync("Marked", kind);

        Assert.True((await DrmOfAsync(id)).SteamApi);
        Assert.Equal(LaunchDecision.Refused, await _workspace.DecisionAsync(id));
        var title = Assert.Single(await _workspace.Library.GetTitlesAsync(Token));
        Assert.True(title.Refused);
    }

    // A program that only asks for the library does not find it, and the end of the game says which file is missing.
    [Theory]
    [InlineData("steam-api-import")]
    [InlineData("steam-api-delay")]
    [InlineData("odd-program-name")]
    public async Task AnImportOfTheSteamApiAloneRefusesNothing(string kind)
    {
        var id = await _workspace.ImportAsync("Marked", kind);

        Assert.False((await DrmOfAsync(id)).SteamApi);
        Assert.Equal(LaunchDecision.Direct, await _workspace.DecisionAsync(id));
    }

    [Fact]
    public async Task AWrapperIsRecordedAndRefusesNothing()
    {
        var id = await _workspace.ImportAsync("Wrapped", "wrapper");

        var drm = await DrmOfAsync(id);
        Assert.Equal((false, true), (drm.SteamApi, drm.SteamStub));
        Assert.Equal(LaunchDecision.Direct, await _workspace.DecisionAsync(id));
    }

    [Theory]
    [InlineData("a program that cannot be read")]
    [InlineData("a main program that is cut off")]
    [InlineData("a cut-off import table")]
    [InlineData("a link")]
    public async Task WhatCannotBeRuledOutSetsNoMarkerAndRefusesNothing(string what)
    {
        var id = await _workspace.ImportAsync(
            "Orchard",
            what switch
            {
                "a program that cannot be read" => "unparseable-program",
                "a main program that is cut off" => "malformed",
                _ => "clean",
            });
        var folder = _workspace.Importer.InstallFolderOf(id);
        if (what == "a cut-off import table")
        {
            var program = Path.Combine(folder, "game.exe");
            var bytes = await File.ReadAllBytesAsync(program, Token);

            // The name address of the first import descriptor now points far outside the image.
            bytes.AsSpan(0x600 + 12, 4).Fill(0x7F);
            await File.WriteAllBytesAsync(program, bytes, Token);
        }
        else if (what == "a link")
        {
            ImportWorkspace.LinkFolder(Path.Combine(folder, "redist"), _workspace.Outside("steam", "steam-api-file"));
        }

        var found = await _workspace.Importer.RefreshAsync(id, Token);

        // The classifier cannot rule it out, and the entry keeps only what was found.
        Assert.Contains(found.Findings, finding => !finding.Certain);
        var drm = await DrmOfAsync(id);
        Assert.Equal((false, false), (drm.SteamApi, drm.SteamStub));
        Assert.Equal(LaunchDecision.Direct, await _workspace.DecisionAsync(id));
        Assert.False(Assert.Single(await _workspace.Library.GetTitlesAsync(Token)).Refused);
    }

    [Theory]
    [InlineData("a file")]
    [InlineData("a link")]
    public async Task AFileOrLinkOfSteamsAddedLaterRefusesTheTitleUntilItIsGone(string what)
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        var marker = Path.Combine(_workspace.Importer.InstallFolderOf(id), "steam_api.dll");
        if (what == "a file")
        {
            await File.WriteAllTextAsync(marker, "x", Token);
        }
        else
        {
            ImportWorkspace.LinkFolder(marker, _workspace.Outside("elsewhere", "clean"));
        }

        await _workspace.Importer.RefreshAsync(id, Token);

        Assert.Equal(LaunchDecision.Refused, await _workspace.DecisionAsync(id));

        if (what == "a file")
        {
            File.Delete(marker);
        }
        else
        {
            Directory.Delete(marker);
        }

        await _workspace.Importer.RefreshAsync(id, Token);

        Assert.Equal(LaunchDecision.Direct, await _workspace.DecisionAsync(id));
    }

    // An older version stored true for what it could not rule out, and no where the user declared no CEG.
    [Fact]
    public async Task AnEntryOfAnOlderVersionIsCorrectedWhenItsFilesAreReadAgain()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        await _workspace.Device.UpdateAsync(
            id,
            entry => entry! with { Drm = new() { SteamApi = true, SteamStub = true, Ceg = CegStatus.No } },
            Token);
        Assert.Equal(LaunchDecision.Refused, await _workspace.DecisionAsync(id));

        await _workspace.Importer.RefreshAsync(id, Token);

        Assert.Equal(
            new DrmClassification { SteamApi = false, SteamStub = false, SteamAppIdFile = false, Ceg = CegStatus.Unknown },
            await DrmOfAsync(id));
        Assert.Equal(LaunchDecision.Direct, await _workspace.DecisionAsync(id));
    }

    [Fact]
    public async Task AStoredDeclarationOfAnOlderVersionIsReadAndMakesNoDifference()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        await _workspace.Device.UpdateAsync(id, entry => entry! with { Drm = entry.Drm! with { Ceg = CegStatus.No } }, Token);

        var title = await _workspace.Compat.LoadAsync(id, Token);

        Assert.Equal(TitleEntryStatus.Loaded, title.Device.Status);
        Assert.Equal((CegStatus.No, LaunchDecision.Direct), (title.Effective.Drm!.Ceg, title.Effective.Launch));
    }

    [Fact]
    public async Task AReviewedLocalTitleTakesItsIdentityProgramAndSettings()
    {
        var source = _workspace.Outside("whatever", "clean");
        var hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(source, "game.exe"))));
        _workspace.Review("local-lantern", $$"""
            {
              "schemaVersion": 1,
              "id": { "exeSha256": ["{{hash}}"], "slug": "lantern" },
              "name": "Lantern",
              "executable": { "path": "game.exe", "workingDirectory": "data", "arguments": ["-windowed"] },
              "architecture": "x86_64",
              "drm": { "steamApi": false, "steamStub": false, "steamAppIdFile": false, "ceg": "no" },
              "launch": "direct",
              "memoryEstimateMiB": 700
            }
            """);

        var candidate = await _workspace.Importer.InspectAsync(source, Token);
        var id = await _workspace.Importer.ImportAsync(candidate, "game.exe", candidate.SuggestedName, null, Token);

        Assert.Equal("local-lantern", id.ToString());
        Assert.Equal("Lantern", candidate.SuggestedName);
        var title = await _workspace.Compat.LoadAsync(id, Token);
        Assert.Equal(ReviewedClassificationUse.Used, title.Effective.ReviewedClassification);
        Assert.Equal(LaunchDecision.Direct, title.Effective.Launch);
        Assert.Equal(700, title.Effective.MemoryEstimateMiB);

        // The import writes the program's path alone, and the program is the reviewed one.
        Assert.Equal("data", title.Effective.Executable!.WorkingDirectory);
        Assert.Equal(["-windowed"], title.Effective.Executable.Arguments!);

        var twice = await _workspace.Importer.InspectAsync(_workspace.Outside("again", "clean"), Token);
        var refusal = await Assert.ThrowsAsync<ImportException>(
            () => _workspace.Importer.ImportAsync(twice, "game.exe", "Lantern", null, Token));

        // The refusal names the way on.
        Assert.Equal(AddTexts.AlreadyInLibrary, refusal.Message);
        Assert.Contains("remove the one in the library first", refusal.Message, StringComparison.Ordinal);
        using var chinese = EnglishTexts.Chinese();
        Assert.Contains("得先删掉", AddTexts.AlreadyInLibrary, StringComparison.Ordinal);
    }

    // A game that no review names is added beside the first, and one that a review names is refused while
    // the first is there, so the advice after a game is to remove the first and then to add the copy.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AGameAddedAgainStandsBesideTheFirstAndTheAdviceSaysToRemoveThatBefore(bool chinese)
    {
        var first = await _workspace.ImportAsync("Lantern", "clean");
        var copy = await _workspace.Importer.InspectAsync(_workspace.Outside("Lantern", "clean"), Token);
        var again = await _workspace.Importer.ImportAsync(copy, "game.exe", "Lantern", null, Token);

        Assert.Equal(("local-lantern", "local-lantern-2"), (first.ToString(), again.ToString()));
        Assert.Equal(2, _workspace.Installed().Length);

        using var language = chinese ? EnglishTexts.Chinese() : null;
        var order = chinese ? "完整的一份.*删掉.*导入" : "complete copy.*remove.*add";
        Assert.Matches(order, GameEndTexts.FilesMayBeIncomplete);
        Assert.Matches(order, GameEndTexts.FileMayBeMissing("example.dll"));
    }

    [Fact]
    public async Task RemovingATitleDeletesItsFilesAndEntry()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");

        await _workspace.Importer.RemoveAsync(id, Token);

        Assert.Empty(_workspace.Installed());
        Assert.Empty(await _workspace.Compat.Device.LoadAllAsync(Token));
        Assert.Empty(await _workspace.Library.GetTitlesAsync(Token));
    }

    // Shared presets stay, and so do those of a Steam title, whose removal is not the importer's (C-0008 section 7).
    [Fact]
    public async Task RemovingATitleDeletesTheControlPresetsThatBelongToIt()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        var steam = TitleId.Steam(4100000900);
        foreach (var title in new[] { id, steam, null })
        {
            await _workspace.Presets.SaveAsync(new(ControlPresetNames.NewOwn(), title, TestPresets.Orchard), Token);
        }

        Assert.True(_workspace.Importer.HasOwnControlPresets(id));

        await _workspace.Importer.RemoveAsync(id, Token);

        Assert.False(_workspace.Importer.HasOwnControlPresets(id));
        Assert.True(_workspace.Importer.HasOwnControlPresets(steam));
        Assert.Single(await _workspace.Presets.ListAsync(null, Token));
    }

    // Without its entry the title would be gone from the library, and nobody could remove the rest.
    [Fact]
    public async Task ARemovalThatCannotDeleteThePresetsCanBeRepeated()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        await _workspace.Presets.SaveAsync(new(ControlPresetNames.NewOwn(), id, TestPresets.Orchard), Token);
        var folder = Path.Combine(_workspace.Storage.PathOf(StorageLayout.Controls), id.ToString());
        using (ImportWorkspace.HoldFolder(folder))
        {
            await Assert.ThrowsAsync<ImportException>(() => _workspace.Importer.RemoveAsync(id, Token));
        }

        Assert.Equal(id, Assert.Single(await _workspace.Library.GetTitlesAsync(Token)).Id);
        await _workspace.Importer.RemoveAsync(id, Token);
        Assert.Empty(await _workspace.Library.GetTitlesAsync(Token));
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public async Task NoLogLineNamesAFileOrFolder()
    {
        var id = await _workspace.ImportAsync("Secret Orchard", "steam-api-import");
        await _workspace.Importer.RemoveAsync(id, Token);

        Assert.All(_workspace.Log.Lines, line =>
        {
            Assert.DoesNotContain("orchard", line.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("engine.dll", line.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(_workspace.Root, line.Message, StringComparison.Ordinal);
        });
    }

    private async Task<DrmClassification> DrmOfAsync(TitleId id) =>
        (await _workspace.Device.LoadAsync(id, Token)).Entry!.Drm!;

    private string[] Files(TitleId id) =>
        [.. Directory.GetFiles(_workspace.Importer.InstallFolderOf(id), "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(file => file + " " + Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))))];

    private sealed class InlineProgress(Action<ImportProgress> report) : IProgress<ImportProgress>
    {
        public void Report(ImportProgress value) => report(value);
    }
}
