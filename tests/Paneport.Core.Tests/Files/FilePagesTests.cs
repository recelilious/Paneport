// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.IO.Compression;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Shelf;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Files;

/// <summary>The pages of the file manager over a real folder of the test's own.</summary>
public sealed class FilePagesTests : IAsyncDisposable
{
    private readonly FileWorkspace _workspace = new();
    private readonly ShelfFixture _fixture = new();
    private readonly FakeFilePages _iOS = new();
    private readonly HeldLibrary _plans = new();
    private readonly List<FileManager> _managers = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        // A page that came back reads its folder again, which holds files open for a moment.
        if (_fixture.Fakes.Files is not null)
        {
            foreach (var page in _fixture.Frame.PagesOf(FrameTabKind.Files).Pages)
            {
                await (page is FolderPageViewModel folder ? folder.Reading : ((FileRowsPageViewModel)page).Reading);
            }
        }

        // The copies of a share go in the background once they were read. They must not go under the hands of the
        // workspace, which deletes the same folders.
        for (var attempt = 0; attempt < 2000 && !_iOS.GoesOnReading && _workspace.HoldsShares(); attempt++)
        {
            await Task.Delay(5, CancellationToken.None);
        }

        _managers.ForEach(manager => manager.Dispose());
        _workspace.Dispose();
    }

    [Fact]
    public async Task TheFilesTabStandsBetweenTheDownloadsAndTheSettings()
    {
        await PlacesAsync();

        Assert.Equal(
            ["Library", "Downloads", "Files", "Settings", "Search"], _fixture.Frame.Tabs.Select(tab => tab.Title));
        await _fixture.SelectAsync(FrameTabKind.Settings);
        Assert.IsType<SettingsPageViewModel>(_fixture.Frame.SelectedPages.Top);
    }

    [Fact]
    public async Task ThePlacesAreRowsAndImportedIsMadeWhenItIsOpened()
    {
        _workspace.AddSteamTitle();
        _workspace.AddAddedTitle();
        _workspace.AddDrive();
        _workspace.AddDrive("local-lantern");
        Directory.Delete(_workspace.Imported);
        var page = await PlacesAsync();

        Assert.Equal(["places", "own"], page.Groups.Select(group => group.Key));
        Assert.Equal(["Program folders", "Drive C", "Imported", "Exported"], Names(page.Groups[0]));
        Assert.Equal("2", ((PlainRowViewModel)page.Groups[0].Rows[0]).Value);
        Assert.Equal(("Own Windows files", "Drive C of Lantern"), (page.Groups[1].Header, Names(page.Groups[1]).Single()));
        Assert.Equal(("", FileTexts.NoSecretsHere), (page.Groups[0].Footer, page.Groups[1].Footer));

        await TapAsync(page.Groups[0].Rows[0]);
        var titles = (FileTitlesPageViewModel)_fixture.Frame.SelectedPages.Top;
        Assert.Equal(
            [("Lantern", "From a file"), ("Orchard", "Steam")],
            titles.Groups[0].Rows.Cast<PlainRowViewModel>().Select(row => (row.Name, row.Detail)));
        _fixture.Frame.SelectedPages.GoBackFrom(titles);

        await TapAsync(page.Groups[0].Rows[2]);
        var imported = (FolderPageViewModel)_fixture.Frame.SelectedPages.Top;
        Assert.True(Directory.Exists(_workspace.Imported));
        Assert.Equal(("Imported", FileTexts.EmptyFolder), (imported.Header, imported.EmptyText));
        Assert.Equal(string.Empty, imported.SelectText);
    }

    [Fact]
    public async Task WithoutOwnPrefixesThereIsOneGroupAndNoRowForAPlaceThatIsNotThere()
    {
        Directory.Delete(_workspace.Exported);
        var page = await PlacesAsync();

        var group = Assert.Single(page.Groups);
        Assert.Equal(["Imported"], Names(group));
        Assert.Equal(FileTexts.NoSecretsHere, group.Footer);
    }

    [Fact]
    public async Task FoldersComeFirstAndNumbersGoByTheirValue()
    {
        foreach (var name in new[] { "b.txt", "file 10.txt", "File 2.txt", "A.txt" })
        {
            FileWorkspace.Write(_workspace.Imported, name, "12345");
        }

        FileWorkspace.Write(_workspace.Imported, "z/one.txt");
        var page = await ImportedAsync();

        Assert.Equal(["z", "A.txt", "b.txt", "File 2.txt", "file 10.txt"], page.Entries.Select(entry => entry.Name));
        Assert.Equal(("1 item", "5 B"), (page.Entries[0].Line, page.Entries[1].Line));
        Assert.Equal((FileItemKind.Folder, FileItemKind.Text), (page.Entries[0].Kind, page.Entries[1].Kind));
        Assert.Null(page.EmptyText);
    }

    [Fact]
    public async Task AFolderThatCannotBeReadSaysSoAndNoNumber()
    {
        FileWorkspace.Write(_workspace.Imported, "box/a.txt");
        var entry = (await ImportedAsync()).Entries.Single();

        entry.Show(entry.Item with { Size = 0, IsUnreadable = true }, []);

        Assert.Equal("Cannot be read", entry.Line);
    }

    [Fact]
    public async Task TheMenuOffersOnlyWhatTheEntryAllows()
    {
        _workspace.AddSteamTitle();
        var page = await TitleAsync("Orchard");

        Assert.Equal(["Copy"], MenuOf(page, "orchard.exe"));
        Assert.Equal(["Copy"], MenuOf(page, "filter.sys"));
        Assert.Equal(["Copy", "Share"], MenuOf(page, "bin"));
        Assert.Equal(["Copy", "Move", "Rename", "Share", "Delete"], MenuOf(page, "mods"));
    }

    [Fact]
    public async Task WhileAGameRunsNothingCanBeChanged()
    {
        FileWorkspace.Write(_workspace.Imported, "a.zip");
        _workspace.GameRuns = true;
        var page = await ImportedAsync();

        Assert.Equal((FileTexts.Refusal(FileProblem.GameRuns), null), (page.Note, page.NoteButton));
        Assert.Empty(page.AddItems);
        Assert.Equal(["Copy", "Share"], MenuOf(page, "a.zip"));
        await InvokeAsync(page, "a.zip", "Copy");
        Assert.Equal(("Copy 1 item", ""), (page.Bar?.Text, page.Bar?.PutText));
        Assert.Null(page.Bar?.Put);
    }

    // The download goes on or is cancelled on the title's page. The way back leads here, where the folder is read again.
    [Fact]
    public async Task TheFolderOfATitleWithAnUnfinishedDownloadLeadsToItsPageAndBack()
    {
        const uint App = FileWorkspace.App;
        _workspace.AddSteamTitle();
        var download = SteamSamples.Download(App, "Orchard", InstallStatus.Paused) with { IsUpdate = true };
        _workspace.Steam.Publish(SteamSamples.State([], download));
        var page = await TitleAsync("Orchard");
        _fixture.Publish([SteamSamples.Installed(App, "Orchard") with { IsUpdatePending = true }], download);
        await page.Reading;
        Assert.Equal((FileTexts.DownloadNotFinished, "Open its page"), (page.Note, page.NoteButton?.Text));
        Assert.Empty(page.AddItems);

        await RunAsync(page.NoteButton!.Command);
        var title = Assert.IsType<TitlePageViewModel>(_fixture.Frame.SelectedPages.Top);
        Assert.Equal(
            (FrameTabKind.Files, "Orchard", TitleAction.Resume), (_fixture.Frame.SelectedTab, title.Header, title.Action));

        _workspace.Steam.Publish(SteamSamples.State([]));
        _fixture.Frame.SelectedPages.GoBackFrom(title);
        await page.Reading;
        Assert.Same(page, Top);
        Assert.Equal((string.Empty, null), (page.Note, page.NoteButton));
        Assert.NotEmpty(page.AddItems);
    }

    [Fact]
    public async Task DeleteAsksFirstAndCancelKeepsTheFile()
    {
        var path = FileWorkspace.Write(_workspace.Imported, "a.txt", "12345");
        var page = await ImportedAsync();

        var work = InvokeAsync(page, "a.txt", "Delete");
        var question = await AskedAsync(page);
        Assert.Equal(("Delete \"a.txt\"?", "1 file, 5 B. This cannot be undone."), (question.Title, question.Text));
        Assert.Equal(("Delete", "Cancel", true, null), (question.YesText, question.NoText, question.IsDestructive, question.OtherText));
        question.No.Execute(null);
        await work;
        Assert.True(File.Exists(path));

        work = InvokeAsync(page, "a.txt", "Delete");
        (await AskedAsync(page)).Yes.Execute(null);
        await work;
        await page.Reading;
        Assert.False(File.Exists(path));
        Assert.Empty(page.Entries);
    }

    [Fact]
    public async Task ADeleteOfWindowsFilesSaysSo()
    {
        _workspace.AddDrive();
        var page = await DriveAsync();
        await OpenAsync(page, "windows");
        var windows = Top;

        var work = InvokeAsync(windows, "system32", "Delete");
        var question = await AskedAsync(windows);

        Assert.StartsWith(FileTexts.WindowsFiles, question.Text, StringComparison.Ordinal);
        question.No.Execute(null);
        await work;
    }

    [Fact]
    public async Task ASecondTapStartsNoSecondWork()
    {
        var first = FileWorkspace.Write(_workspace.Imported, "a.txt");
        var second = FileWorkspace.Write(_workspace.Imported, "b.txt");
        var page = await ImportedAsync();

        var work = InvokeAsync(page, "a.txt", "Delete");
        var question = await AskedAsync(page);
        await SoonAsync(InvokeAsync(page, "b.txt", "Delete"));
        await SoonAsync(InvokeAsync(page, "a.txt", "Delete"));

        Assert.Same(question, page.Question);
        Assert.Equal(string.Empty, page.Refusal);
        question.Yes.Execute(null);
        question.Yes.Execute(null);
        await work;
        Assert.False(File.Exists(first));
        Assert.True(File.Exists(second));
        Assert.Null(page.Question);
    }

    [Fact]
    public async Task APageThatIsLeftWithItsQuestionOpenDeletesNothing()
    {
        var path = FileWorkspace.Write(_workspace.Imported, "a.txt");
        var page = await ImportedAsync();
        var work = InvokeAsync(page, "a.txt", "Delete");
        var question = await AskedAsync(page);

        await _fixture.SelectAsync(FrameTabKind.Library);
        await work;
        question.Yes.Execute(null);

        Assert.Null(page.Question);
        Assert.True(File.Exists(path));
        await _fixture.SelectAsync(FrameTabKind.Files);
        work = InvokeAsync(page, "a.txt", "Delete");
        (await AskedAsync(page)).Yes.Execute(null);
        await work;
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task ACopyAsksAboutNamesThatAreThereAndStaysOnTheDesk()
    {
        FileWorkspace.Write(_workspace.Imported, "a.txt", "new");
        var target = FileWorkspace.Write(_workspace.Imported, "box/a.txt", "old");
        var page = await ImportedAsync();
        await InvokeAsync(page, "a.txt", "Copy");
        await OpenAsync(page, "box");
        var box = Top;
        Assert.Equal(("Copy 1 item", "Put here"), (box.Bar!.Text, box.Bar.PutText));

        var work = PutAsync(box);
        var question = await AskedAsync(box);
        Assert.Equal(
            ("\"a.txt\" is there already", "With Replace, the file that is here now is gone."),
            (question.Title, question.Text));
        Assert.Equal(("Replace", "Keep both", true), (question.YesText, question.OtherText, question.IsDestructive));
        question.No.Execute(null);
        await work;
        Assert.Equal("old", File.ReadAllText(target));
        Assert.Single(Directory.GetFileSystemEntries(Path.GetDirectoryName(target)!));

        work = PutAsync(box);
        (await AskedAsync(box)).Other!.Execute(null);
        await work;
        Assert.Equal("old", File.ReadAllText(target));
        Assert.Equal("new", File.ReadAllText(Path.Combine(_workspace.Imported, "box", "a 2.txt")));

        work = PutAsync(box);
        (await AskedAsync(box)).Yes.Execute(null);
        await work;
        Assert.Equal("new", File.ReadAllText(target));
        Assert.Equal("Copy 1 item", box.Bar?.Text);
    }

    [Theory]
    [InlineData("x.txt", 1)]
    [InlineData("y.txt", 0)]
    public async Task AReplaceOfFoldersSaysThatTheyAreJoined(string there, int replaced)
    {
        FileWorkspace.Write(_workspace.Imported, "data/x.txt", "new");
        FileWorkspace.Write(_workspace.Imported, $"box/data/{there}", "old");
        var page = await ImportedAsync();
        await InvokeAsync(page, "data", "Copy");
        await OpenAsync(page, "box");
        var box = Top;

        var work = PutAsync(box);
        var question = await AskedAsync(box);

        Assert.Equal(FileTexts.ReplaceJoins(replaced), question.Text);
        question.No.Execute(null);
        await work;
    }

    // The page does not read again for what came in from outside, but the plan looks at the disk.
    [Fact]
    public async Task AJoinOfFoldersIsSaidAlsoWhenThePageDoesNotKnowTheFolder()
    {
        FileWorkspace.Write(_workspace.Imported, "data/x.txt", "new");
        Directory.CreateDirectory(Path.Combine(_workspace.Imported, "box"));
        var page = await ImportedAsync();
        await InvokeAsync(page, "data", "Copy");
        await OpenAsync(page, "box");
        var box = Top;
        await box.Reading;
        FileWorkspace.Write(_workspace.Imported, "box/data/keep.txt", "old");

        var work = PutAsync(box);
        var question = await AskedAsync(box);

        Assert.Equal(FileTexts.ReplaceJoins(0), question.Text);
        question.No.Execute(null);
        await work;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMoveOfAWindowsFileToANameThatIsThereSaysThatItChanges(bool replaceRefused)
    {
        _workspace.AddDrive();
        var there = Path.Combine(_workspace.Imported, "kernel.dll");
        if (replaceRefused)
        {
            Directory.CreateDirectory(there);
        }
        else
        {
            File.WriteAllText(there, "old");
        }

        var page = await DriveAsync();
        await OpenAsync(page, "windows");
        var windows = Top;
        await OpenAsync(windows, "system32");
        var system = Top;
        await InvokeAsync(system, "kernel.dll", "Move");
        var imported = await ImportedFromRootAsync();

        var work = PutAsync(imported);
        var question = await AskedAsync(imported);

        Assert.StartsWith(FileTexts.WindowsFilesChange, question.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(FileTexts.WindowsFiles, question.Text, StringComparison.Ordinal);
        question.No.Execute(null);
        await work;
    }

    [Fact]
    public async Task AReplaceThatThePlanRefusesHasNoButton()
    {
        _workspace.AddSteamTitle();
        FileWorkspace.Write(_workspace.Imported, "orchard.exe", "mine");
        var page = await ImportedAsync();
        await InvokeAsync(page, "orchard.exe", "Copy");
        var title = await TitleAsync("Orchard");

        var work = PutAsync(title);
        var question = await AskedAsync(title);

        Assert.Equal(("Keep both", null, false), (question.YesText, question.OtherText, question.IsDestructive));
        Assert.Contains(FileTexts.ReplacesPrograms(1), question.Text, StringComparison.Ordinal);
        question.No.Execute(null);
        await work;
        Assert.Equal("orchard.exe", File.ReadAllText(Path.Combine(_workspace.Game, "orchard.exe")));
    }

    [Fact]
    public async Task AMoveLeavesTheDeskAndCancelTakesTheEntriesOffIt()
    {
        FileWorkspace.Write(_workspace.Imported, "a.txt");
        Directory.CreateDirectory(Path.Combine(_workspace.Imported, "box"));
        var page = await ImportedAsync();
        await InvokeAsync(page, "a.txt", "Move");
        Assert.Equal("Move 1 item", page.Bar?.Text);
        page.Bar!.Cancel.Execute(null);
        Assert.Null(page.Bar);

        await InvokeAsync(page, "a.txt", "Move");
        await OpenAsync(page, "box");
        var box = Top;
        await PutAsync(box);
        await box.Reading;

        Assert.Null(box.Bar);
        Assert.Equal(["a.txt"], box.Entries.Select(entry => entry.Name));
        Assert.False(File.Exists(Path.Combine(_workspace.Imported, "a.txt")));
    }

    [Fact]
    public async Task AMoveOfAFileOfSteamAsksFirst()
    {
        _workspace.AddSteamTitle();
        var page = await TitleAsync("Orchard");
        await OpenAsync(page, "data");
        var data = Top;
        await InvokeAsync(data, "notes.txt", "Move");
        _fixture.Frame.SelectedPages.GoBackFrom(data);
        await page.Reading;
        await OpenAsync(page, "mods");
        var mods = Top;

        var work = PutAsync(mods);
        var question = await AskedAsync(mods);

        Assert.Equal(("Move \"notes.txt\"?", "Move", FileTexts.SteamFilesChange), (question.Title, question.YesText, question.Text));
        question.No.Execute(null);
        await work;
        Assert.True(File.Exists(Path.Combine(_workspace.Game, "data", "notes.txt")));
    }

    [Fact]
    public async Task WhatIsNoLongerThereLeavesTheDesk()
    {
        var path = FileWorkspace.Write(_workspace.Imported, "a.txt");
        FileWorkspace.Write(_workspace.Imported, "b.txt");
        var page = await ImportedAsync();
        page.ToggleSelectCommand.Execute(null);
        await TickAsync(page, "a.txt", "b.txt");
        await RunAsync(page.SelectionActions[0].Command);
        Assert.Equal("Copy 2 items", page.Bar?.Text);

        File.Delete(path);
        await _fixture.SelectAsync(FrameTabKind.Library);
        await _fixture.SelectAsync(FrameTabKind.Files);
        await page.Reading;

        Assert.Equal("Copy 1 item", page.Bar?.Text);
    }

    [Fact]
    public async Task TheTickedEntriesOfferWhatAllOfThemAllow()
    {
        _workspace.AddSteamTitle();
        var page = await TitleAsync("Orchard");
        page.ToggleSelectCommand.Execute(null);
        Assert.True(page.IsSelecting);
        Assert.Equal("Done", page.SelectText);
        Assert.Equal([false, false, false, false], Enabled(page));

        await TickAsync(page, "mods");
        Assert.Equal([true, true, true, true], Enabled(page));
        await TickAsync(page, "bin");
        Assert.Equal([true, false, true, false], Enabled(page));
        await TickAsync(page, "bin", "orchard.exe");
        Assert.Equal([true, false, false, false], Enabled(page));

        await _fixture.SelectAsync(FrameTabKind.Library);
        Assert.False(page.IsSelecting);
        Assert.DoesNotContain(page.Entries, entry => entry.IsTicked);
    }

    [Fact]
    public async Task ANameThatIsNotAllowedIsRefusedAndAskedForAgain()
    {
        FileWorkspace.Write(_workspace.Imported, "a.txt");
        FileWorkspace.Write(_workspace.Imported, "b.txt");
        var page = await ImportedAsync();

        var work = InvokeAsync(page, "a.txt", "Rename");
        var asked = await NameAskedAsync(page);
        Assert.Equal(("Rename", "a.txt", 1), (asked.Title, asked.Text, asked.Selected));
        asked.Ok.Execute("B.txt");
        await UntilAsync(() => page.Refusal.Length > 0);
        Assert.Equal(FileTexts.Refusal(FileProblem.NameTaken), page.Refusal);
        Assert.Null(page.NameQuestion);
        page.DismissRefusalCommand.Execute(null);

        asked = await NameAskedAsync(page);
        Assert.Equal("B.txt", asked.Text);
        asked.Ok.Execute("c.txt");
        await work;
        Assert.True(File.Exists(Path.Combine(_workspace.Imported, "c.txt")));
        Assert.Equal(string.Empty, page.Refusal);
    }

    [Fact]
    public async Task ARenameOfAWindowsFileAsksFirst()
    {
        _workspace.AddDrive();
        var page = await DriveAsync();
        await OpenAsync(page, "windows");
        var windows = Top;

        var work = InvokeAsync(windows, "system32", "Rename");
        (await NameAskedAsync(windows)).Ok.Execute("other");
        var question = await AskedAsync(windows);
        Assert.Equal(FileTexts.WindowsFilesChange, question.Text);
        question.No.Execute(null);
        await work;

        Assert.True(Directory.Exists(Path.Combine(_workspace.Drive, "windows", "system32")));
    }

    [Fact]
    public async Task ANewFolderTakesTheNameThatWasTyped()
    {
        Directory.CreateDirectory(Path.Combine(_workspace.Imported, "New folder"));
        var page = await ImportedAsync();

        var work = RunAsync(page.AddItems[0].Command);
        var asked = await NameAskedAsync(page);
        Assert.Equal("New folder 2", asked.Text);
        asked.Ok.Execute("Maps");
        await work;

        Assert.True(Directory.Exists(Path.Combine(_workspace.Imported, "Maps")));
    }

    [Fact]
    public async Task ALongWorkShowsHowFarItIsAndCanBeCancelled()
    {
        FileWorkspace.Write(_workspace.Imported, "a.txt");
        Directory.CreateDirectory(Path.Combine(_workspace.Imported, "box"));
        using var copying = new SemaphoreSlim(0);
        using var release = new SemaphoreSlim(0);
        var page = await ImportedAsync(new FailingOps(beforeCopy: _ =>
        {
            copying.Release();
            release.Wait(TimeSpan.FromSeconds(30), Token);
        }));
        await InvokeAsync(page, "a.txt", "Copy");
        await OpenAsync(page, "box");
        var box = Top;

        var work = PutAsync(box);
        Assert.True(await copying.WaitAsync(TimeSpan.FromSeconds(30), Token));
        _fixture.Advance(TimeSpan.FromMilliseconds(499));
        Assert.Equal("Copy 1 item", box.Bar?.Text);
        _fixture.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(("Copying", ""), (box.Bar?.Text, box.Bar?.PutText));

        // Another work is not started, and says why.
        await SoonAsync(RunAsync(box.AddItems[1].Command));
        Assert.Equal((FileTexts.StillWorking, 0), (box.Refusal, _iOS.Picked));
        box.DismissRefusalCommand.Execute(null);

        box.Bar!.Cancel.Execute(null);
        release.Release();
        await work;
        await box.Reading;

        Assert.Empty(box.Entries);
        Assert.Equal(("Copy 1 item", string.Empty), (box.Bar?.Text, box.Refusal));
    }

    [Fact]
    public async Task APlanThatTakesLongShowsAndItsCancelEndsIt()
    {
        var path = FileWorkspace.Write(_workspace.Imported, "a.txt");
        var page = await ImportedAsync(library: _plans);
        _plans.Hold();

        var work = InvokeAsync(page, "a.txt", "Delete");
        _fixture.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal(("Working", "Cancel"), (page.Bar?.Text, page.Bar?.CancelText));
        page.Bar!.Cancel.Execute(null);
        await SoonAsync(work);
        _plans.Release();

        Assert.True(File.Exists(path));
        Assert.Equal((null, string.Empty, null), (page.Question, page.Refusal, page.Bar));
    }

    [Fact]
    public async Task ADeletionIsCalledOneOnlyAfterTheYes()
    {
        FileWorkspace.Write(_workspace.Imported, "a.txt");
        using var renaming = new SemaphoreSlim(0);
        using var release = new SemaphoreSlim(0);
        var page = await ImportedAsync(
            new FailingOps(beforeMove: number =>
            {
                if (number == 2)
                {
                    renaming.Release();
                    release.Wait(TimeSpan.FromSeconds(30), Token);
                }
            }),
            _plans);
        _plans.Hold();

        var work = InvokeAsync(page, "a.txt", "Delete");
        _fixture.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal("Working", page.Bar?.Text);
        _plans.Release();
        (await AskedAsync(page)).Yes.Execute(null);
        Assert.True(await renaming.WaitAsync(TimeSpan.FromSeconds(30), Token));
        _fixture.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal("Deleting, 0%", page.Bar?.Text);

        release.Release();
        await work;
    }

    [Fact]
    public async Task TheCancelOfTheHeldEntriesAlsoEndsTheirPlan()
    {
        var path = FileWorkspace.Write(_workspace.Imported, "a.txt");
        Directory.CreateDirectory(Path.Combine(_workspace.Imported, "box"));
        var page = await ImportedAsync(library: _plans);
        await InvokeAsync(page, "a.txt", "Move");
        await OpenAsync(page, "box");
        var box = Top;
        await box.Reading;
        _plans.Hold();

        var work = PutAsync(box);
        Assert.Equal("Move 1 item", box.Bar?.Text);
        box.Bar!.Cancel.Execute(null);
        _plans.Release();
        await SoonAsync(work);

        Assert.True(File.Exists(path));
        Assert.Null(box.Bar);
        Assert.Equal(string.Empty, box.Refusal);
    }

    [Fact]
    public async Task NothingShowsWhileAQuestionIsOpenAndTheHalfSecondCountsAnew()
    {
        FileWorkspace.Write(_workspace.Imported, "a.txt", "new");
        FileWorkspace.Write(_workspace.Imported, "box/a.txt", "old");
        using var copying = new SemaphoreSlim(0);
        using var release = new SemaphoreSlim(0);
        var page = await ImportedAsync(new FailingOps(beforeCopy: _ =>
        {
            copying.Release();
            release.Wait(TimeSpan.FromSeconds(30), Token);
        }));
        await InvokeAsync(page, "a.txt", "Copy");
        await OpenAsync(page, "box");
        var box = Top;

        var work = PutAsync(box);
        var question = await AskedAsync(box);
        _fixture.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal("Copy 1 item", box.Bar?.Text);
        question.Yes.Execute(null);
        Assert.True(await copying.WaitAsync(TimeSpan.FromSeconds(30), Token));
        _fixture.Advance(TimeSpan.FromMilliseconds(499));
        Assert.Equal("Copy 1 item", box.Bar?.Text);
        _fixture.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal("Copying", box.Bar?.Text);

        release.Release();
        await work;
    }

    [Fact]
    public async Task TheBarHasNoCancelOnceTheRunTakesNone()
    {
        FileWorkspace.Write(_workspace.Imported, "a.txt");
        Directory.CreateDirectory(Path.Combine(_workspace.Imported, "box"));
        using var copying = new SemaphoreSlim(0);
        using var release = new SemaphoreSlim(0);
        var page = await ImportedAsync(new FailingOps(beforeCopy: _ =>
        {
            copying.Release();
            release.Wait(TimeSpan.FromSeconds(30), Token);
        }));
        await InvokeAsync(page, "a.txt", "Copy");
        await OpenAsync(page, "box");
        var box = Top;

        var work = PutAsync(box);
        Assert.True(await copying.WaitAsync(TimeSpan.FromSeconds(30), Token));
        _fixture.Advance(TimeSpan.FromMilliseconds(500));
        box.Desk.Reporting!.Report(new FileProgress(0, 2));
        _fixture.Run();
        Assert.Equal("Cancel", box.Bar?.CancelText);

        // The same percentage as before is news when a cancel is not taken any more.
        box.Desk.Reporting!.Report(new FileProgress(0, 2) { CanCancel = false });
        _fixture.Run();
        Assert.Equal(("Copying, 0%", string.Empty), (box.Bar?.Text, box.Bar?.CancelText));

        release.Release();
        await work;
    }

    [Fact]
    public async Task AWorkOnTickedEntriesShowsItsBarWithoutTheirActions()
    {
        FileWorkspace.Write(_workspace.Imported, "a.txt");
        var page = await ImportedAsync(library: _plans);
        page.ToggleSelectCommand.Execute(null);
        await TickAsync(page, "a.txt");
        _plans.Hold();

        var work = RunAsync(page.SelectionActions[3].Command);
        _fixture.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Empty(page.SelectionActions);
        Assert.Equal(("Working", "Cancel"), (page.Bar?.Text, page.Bar?.CancelText));
        page.ToggleSelectCommand.Execute(null);
        page.ToggleSelectCommand.Execute(null);
        Assert.Empty(page.SelectionActions);
        page.Bar!.Cancel.Execute(null);
        await SoonAsync(work);
        _plans.Release();

        Assert.True(page.IsSelecting);
        Assert.Equal(4, page.SelectionActions.Count);
    }

    [Fact]
    public async Task ALongCopySaysThePercentage()
    {
        FileWorkspace.Write(_workspace.Imported, "a.txt", "same");
        FileWorkspace.Write(_workspace.Imported, "b.txt", "same");
        Directory.CreateDirectory(Path.Combine(_workspace.Imported, "box"));
        using var copying = new SemaphoreSlim(0);
        using var release = new SemaphoreSlim(0);
        var page = await ImportedAsync(new FailingOps(beforeCopy: copy =>
        {
            if (copy == 2)
            {
                copying.Release();
                release.Wait(TimeSpan.FromSeconds(30), Token);
            }
        }));
        page.ToggleSelectCommand.Execute(null);
        await TickAsync(page, "a.txt", "b.txt");
        await RunAsync(page.SelectionActions[0].Command);
        await OpenAsync(page, "box");
        var box = Top;

        var work = PutAsync(box);
        Assert.True(await copying.WaitAsync(TimeSpan.FromSeconds(30), Token));
        _fixture.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal("Copying, 50%", box.Bar?.Text);

        release.Release();
        await work;
    }

    [Fact]
    public async Task AShareThatLeavesFilesOutSaysSoFirst()
    {
        _workspace.AddSteamTitle();
        var page = await TitleAsync("Orchard");

        var work = InvokeAsync(page, "data", "Share");
        var question = await AskedAsync(page);

        Assert.Equal(
            ("Share \"data\"?", "2 files stay out, because files that Steam installed cannot be shared.", "Share", "Cancel", false),
            (question.Title, question.Text, question.YesText, question.NoText, question.IsDestructive));
        question.No.Execute(null);
        await work;
        Assert.Empty(_iOS.Shared);

        await ShareAnywayAsync(page, "data");
        Assert.Single(_iOS.Shared);
    }

    [Fact]
    public async Task AShareOfSeveralEntriesSaysHowManyFilesStayOutOfAll()
    {
        _workspace.AddSteamTitle();
        FileWorkspace.Write(_workspace.Game, "bin/mine.txt");
        var page = await TitleAsync("Orchard");
        page.ToggleSelectCommand.Execute(null);
        await TickAsync(page, "data", "bin", "mods");

        var work = RunAsync(page.SelectionActions.Single(action => action.Text == "Share").Command);
        var question = await AskedAsync(page);

        Assert.Equal(
            ("Share 3 items?", "3 files stay out, because files that Steam installed cannot be shared."),
            (question.Title, question.Text));
        question.Yes.Execute(null);
        await work;
        Assert.Equal(3, Assert.Single(_iOS.Shared).Count);
    }

    [Fact]
    public async Task AShareKeepsItsCopiesAsLongAsAnotherAppReadsThemAndHoldsNoWorkUp()
    {
        _workspace.AddSteamTitle();
        var page = await TitleAsync("Orchard");
        _iOS.GoesOnReading = true;

        await ShareAnywayAsync(page, "data");
        var copy = Assert.Single(_iOS.Shared[0]);
        await InvokeAsync(page, "mods", "Share");

        Assert.Equal(2, _iOS.Shared.Count);
        Assert.True(File.Exists(Path.Combine(copy, "save.sav")));
    }

    [Fact]
    public async Task AShareHandsThePathsOverAndReleasesThemWhenThePageHasGone()
    {
        _workspace.AddSteamTitle();
        var page = await TitleAsync("Orchard");
        _iOS.ShareGate = new TaskCompletionSource();

        var work = ShareAnywayAsync(page, "data");
        await UntilAsync(() => _iOS.Shared.Count == 1);
        var copy = Assert.Single(_iOS.Shared[0]);
        Assert.True(File.Exists(Path.Combine(copy, "save.sav")));
        Assert.False(File.Exists(Path.Combine(copy, "notes.txt")));
        await SoonAsync(InvokeAsync(page, "data", "Share"));
        Assert.Single(_iOS.Shared);

        _iOS.ShareGate.SetResult();
        await work;
        await UntilAsync(() => !Directory.Exists(copy));
    }

    [Fact]
    public async Task AShareThatEndsAfterThePageWasLeftShowsNoSheet()
    {
        _workspace.AddSteamTitle();
        using var copying = new SemaphoreSlim(0);
        using var release = new SemaphoreSlim(0);
        await PlacesAsync(new FailingOps(beforeCopy: _ =>
        {
            copying.Release();
            release.Wait(TimeSpan.FromSeconds(30), Token);
        }));
        var page = await TitleAsync("Orchard");

        var work = ShareAnywayAsync(page, "data");
        Assert.True(await copying.WaitAsync(TimeSpan.FromSeconds(30), Token));
        await _fixture.SelectAsync(FrameTabKind.Library);
        release.Release(100);
        await work;

        Assert.Empty(_iOS.Shared);
        Assert.DoesNotContain(_workspace.StagingEntries(), entry => !entry.EndsWith('/'));
    }

    [Fact]
    public async Task APlacesPageWhoseFirstReadFailedIsReadAgain()
    {
        var added = (FakeLibraryService)_workspace.Options().AddedTitles;
        added.Failure = new IOException();
        var page = await PlacesAsync(library: added);
        await UntilAsync(() => page.Refusal.Length > 0);
        Assert.Empty(page.Groups);

        added.Failure = null;
        page.DismissRefusalCommand.Execute(null);
        await _fixture.SelectAsync(FrameTabKind.Library);
        await _fixture.SelectAsync(FrameTabKind.Files);
        await page.Reading;

        Assert.NotEmpty(page.Groups);
    }

    [Fact]
    public async Task AnImportCopiesWhatWasPickedAndGivesItBack()
    {
        var page = await ImportedAsync();
        await RunAsync(page.AddItems[1].Command);
        Assert.Empty(Directory.GetFileSystemEntries(_workspace.Imported));

        _iOS.Picks = [FileWorkspace.Write(_workspace.Outside, "map.png", "new")];
        await RunAsync(page.AddItems[1].Command);
        await page.Reading;
        Assert.Equal(["map.png"], page.Entries.Select(entry => entry.Name));
        Assert.Equal(1, _iOS.PicksDisposed);

        File.WriteAllText(Path.Combine(_workspace.Imported, "map.png"), "old");
        var work = RunAsync(page.AddItems[1].Command);
        var question = await AskedAsync(page);
        Assert.Equal(1, _iOS.PicksDisposed);
        question.No.Execute(null);
        await work;
        Assert.Equal("old", File.ReadAllText(Path.Combine(_workspace.Imported, "map.png")));
        Assert.Equal(2, _iOS.PicksDisposed);
    }

    [Fact]
    public async Task AnImportShowsThatItWaitsForTheCloudAndItsCancelEndsThat()
    {
        var page = await ImportedAsync();
        _iOS.Picks = [FileWorkspace.Write(_workspace.Outside, "map.png")];
        _iOS.FetchGate = new TaskCompletionSource();

        var work = RunAsync(page.AddItems[1].Command);
        await UntilAsync(() => _iOS.Picked == 1);
        await SoonAsync(Task.Delay(50, Token));
        _fixture.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal(("Importing", "Cancel"), (page.Bar?.Text, page.Bar?.CancelText));

        page.Bar!.Cancel.Execute(null);
        await work;

        Assert.Empty(Directory.GetFileSystemEntries(_workspace.Imported));
        Assert.Equal((1, string.Empty), (_iOS.PicksDisposed, page.Refusal));
    }

    [Fact]
    public async Task AnArchiveIsUnpackedBesideItself()
    {
        var zip = Path.Combine(_workspace.Imported, "pack.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(archive.CreateEntry("one.txt").Open());
            writer.Write("one");
        }

        var page = await ImportedAsync();
        Assert.Equal(["Unzip here", "Copy", "Move", "Rename", "Share", "Delete"], MenuOf(page, "pack.zip"));
        await InvokeAsync(page, "pack.zip", "Unzip here");

        Assert.True(File.Exists(Path.Combine(_workspace.Imported, "pack", "one.txt")));
    }

    [Fact]
    public async Task OnlyAZipArchiveIsOfferedToBeUnpacked()
    {
        foreach (var name in new[] { "old.7z", "old.rar", "PACK.ZIP" })
        {
            FileWorkspace.Write(_workspace.Imported, name);
        }

        var page = await ImportedAsync();

        Assert.Equal("Unzip here", MenuOf(page, "PACK.ZIP").First());
        Assert.DoesNotContain("Unzip here", MenuOf(page, "old.7z"));
        Assert.DoesNotContain("Unzip here", MenuOf(page, "old.rar"));
        Assert.Equal(FileItemKind.Archive, Entry(page, "old.7z").Kind);
    }

    [Fact]
    public async Task APageReadsAgainWhenTheAppComesBackButNotDuringAWork()
    {
        var presence = new FakePresence();
        _fixture.Fakes.Presence = presence;
        var page = await ImportedAsync();
        var path = FileWorkspace.Write(_workspace.Imported, "a.txt");

        presence.Become(AppPresence.Background);
        presence.Become(AppPresence.Active);
        await page.Reading;
        Assert.Equal(["a.txt"], page.Entries.Select(entry => entry.Name));

        var work = InvokeAsync(page, "a.txt", "Delete");
        var question = await AskedAsync(page);
        var reading = page.Reading;
        presence.Become(AppPresence.Background);
        presence.Become(AppPresence.Active);
        Assert.Same(reading, page.Reading);
        Assert.Same(question, page.Question);
        question.No.Execute(null);
        await work;
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task ThePlacesReadAgainWhenTheAppComesBack()
    {
        var presence = new FakePresence();
        _fixture.Fakes.Presence = presence;
        var page = await PlacesAsync();
        _workspace.AddDrive("local-lantern");

        presence.Become(AppPresence.Background);
        presence.Become(AppPresence.Active);
        await page.Reading;

        Assert.Equal(["places", "own"], page.Groups.Select(group => group.Key));
    }

    [Fact]
    public async Task APageReadsAgainWhenADownloadBeginsOrEnds()
    {
        var page = await ImportedAsync();
        FileWorkspace.Write(_workspace.Imported, "a.txt");
        var title = SteamSamples.Owned(SteamSamples.FirstId, "Orchard");
        SteamDownload download(double progress) =>
            SteamSamples.Download(SteamSamples.FirstId, "Orchard", InstallStatus.Downloading, progress);

        _fixture.Publish([title], download(0.1));
        await page.Reading;
        Assert.Single(page.Entries);

        // Progress of the same download is not news.
        var reading = page.Reading;
        _fixture.Publish([title], download(0.2));
        Assert.Same(reading, page.Reading);

        FileWorkspace.Write(_workspace.Imported, "b.txt");
        _fixture.Publish([title]);
        await page.Reading;
        Assert.Equal(2, page.Entries.Count);
    }

    [Fact]
    public async Task APageReadsAgainWhenAGameBeginsOrEnds()
    {
        const uint Id = 4_100_000_200;
        using var games = new SteamGameFixture();
        await games.Files.DirectAsync(Id);
        await games.PrepareDirectAsync(Id);
        games.Prefixes.Gate = new TaskCompletionSource();
        _fixture.Fakes.Games = games.Games;
        var page = await ImportedAsync();
        using var given = CancellationTokenSource.CreateLinkedTokenSource(Token);

        _workspace.GameRuns = true;
        var launch = games.Controller.LaunchAsync(TitleId.Steam(Id), given.Token);
        await page.Reading;
        Assert.Equal(FileTexts.Refusal(FileProblem.GameRuns), page.Note);

        _workspace.GameRuns = false;
        await given.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => launch);
        await page.Reading;
        Assert.Equal(string.Empty, page.Note);
    }

    [Fact]
    public async Task ATapShowsAFileOnce()
    {
        var path = FileWorkspace.Write(_workspace.Imported, "a.txt");
        var page = await ImportedAsync();
        _iOS.PreviewGate = new TaskCompletionSource();

        var first = OpenAsync(page, "a.txt");
        await UntilAsync(() => _iOS.Previewed.Count == 1);
        page.Entries[0].OpenCommand.Execute(null);
        _iOS.PreviewGate.SetResult();
        await first;

        Assert.Equal([path], _iOS.Previewed);
    }

    [Fact]
    public async Task AFolderThatIsGoneSaysSo()
    {
        FileWorkspace.Write(_workspace.Imported, "box/a.txt");
        var page = await ImportedAsync();
        await OpenAsync(page, "box");
        var box = Top;

        Directory.Delete(Path.Combine(_workspace.Imported, "box"), recursive: true);
        await _fixture.SelectAsync(FrameTabKind.Library);
        await _fixture.SelectAsync(FrameTabKind.Files);
        await box.Reading;

        Assert.Empty(box.Entries);
        Assert.Equal(FileTexts.Refusal(FileProblem.NotThere), box.EmptyText);
        Assert.Empty(box.AddItems);
    }

    [Fact]
    public async Task ANewFolderByNameFollowsTheRulesOfNames()
    {
        _workspace.AddDrive();
        FileWorkspace.Write(_workspace.Imported, "Maps/a.txt");
        var manager = _workspace.Manager();
        _managers.Add(manager);
        var imported = await FileWorkspace.LocationAsync(manager, FilePlaceKind.Imported);
        var roaming = await FileWorkspace.LocationAsync(manager, FilePlaceKind.DriveC, "users/paneport/AppData/Local");
        async Task<FileProblem?> problemAsync(FileLocation folder, string name) =>
            (await manager.PlanNewFolderAsync(folder, name, Token)).Refusal?.Problem;

        Assert.Equal(FileProblem.NameTaken, await problemAsync(imported, "maps"));
        Assert.Equal(FileProblem.BadName, await problemAsync(imported, "a/b"));
        Assert.Equal(FileProblem.BadName, await problemAsync(imported, "end."));
        Assert.Equal(FileProblem.Reserved, await problemAsync(roaming, "Steam"));
        Assert.Null(await problemAsync(imported, "Levels"));
    }

    private FolderPageViewModel Top => (FolderPageViewModel)_fixture.Frame.SelectedPages.Top;

    // The workspace's file manager, with added programs that a test can hold back, so that a plan lasts.
    private FileManager Manager(IFileOps? files, ILibraryService? library)
    {
        var options = _workspace.Options();
        return library is null ? _workspace.Manager(files) : new FileManager(
            new FileManagerOptions
            {
                ContainerRoot = options.ContainerRoot,
                Storage = options.Storage,
                AddedTitles = library,
                AddedFolderOf = options.AddedFolderOf,
                SteamLibrary = options.SteamLibrary,
                GameRuns = options.GameRuns,
                ClassifyAgain = options.ClassifyAgain,
                FreeBytes = options.FreeBytes,
                Log = options.Log,
            },
            files ?? new PhysicalFileOps());
    }

    private static IEnumerable<string> Names(RowGroup group) => group.Rows.Select(row => row.Name);

    private static IEnumerable<string> MenuOf(FolderPageViewModel page, string name) =>
        Entry(page, name).Menu.SelectMany(section => section).Select(item => item.Text);

    private static FileEntryViewModel Entry(FolderPageViewModel page, string name) =>
        page.Entries.Single(entry => entry.Name == name);

    private static bool[] Enabled(FolderPageViewModel page) =>
        [.. page.SelectionActions.Select(action => action.Command.CanExecute(null))];

    private static Task RunAsync(ICommand command) => ((IAsyncRelayCommand)command).ExecuteAsync(null);

    private static Task InvokeAsync(FolderPageViewModel page, string name, string action) => RunAsync(
        Entry(page, name).Menu.SelectMany(section => section).Single(item => item.Text == action).Command);

    private static Task OpenAsync(FolderPageViewModel page, string name) => RunAsync(Entry(page, name).OpenCommand);

    private static async Task TickAsync(FolderPageViewModel page, params string[] names)
    {
        foreach (var name in names)
        {
            await OpenAsync(page, name);
        }
    }

    private static Task PutAsync(FolderPageViewModel page) => RunAsync(page.Bar!.Put!);

    private static Task TapAsync(RowViewModel row) => RunAsync(((PlainRowViewModel)row).Command!);

    // A tap that is to do nothing returns at once; one that asks would wait for ever.
    private static Task SoonAsync(Task tap) => tap.WaitAsync(TimeSpan.FromSeconds(10), Token);

    private static async Task UntilAsync(Func<bool> met)
    {
        for (var attempt = 0; attempt < 2000 && !met(); attempt++)
        {
            await Task.Delay(5, Token);
        }

        Assert.True(met(), "It did not come.");
    }

    private static async Task<TitleQuestion> AskedAsync(FolderPageViewModel page)
    {
        await UntilAsync(() => page.Question is not null);
        return page.Question!;
    }

    // Shares a folder that holds files of Steam's, which the page asks about first.
    private static async Task ShareAnywayAsync(FolderPageViewModel page, string name)
    {
        var work = InvokeAsync(page, name, "Share");
        (await AskedAsync(page)).Yes.Execute(null);
        await work;
    }

    private sealed class HeldLibrary : ILibraryService
    {
        private TaskCompletionSource? _gate;

        public void Hold() => _gate = new TaskCompletionSource();

        public void Release() => _gate?.TrySetResult();

        public async Task<IReadOnlyList<Title>> GetTitlesAsync(CancellationToken cancellationToken)
        {
            if (_gate is { } gate)
            {
                await gate.Task.WaitAsync(cancellationToken);
            }

            return [];
        }
    }

    private sealed class FakePresence : IAppPresence
    {
        public AppPresence Current { get; private set; }

        public event EventHandler? Changed;

        public void Become(AppPresence presence)
        {
            Current = presence;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private static async Task<NameQuestion> NameAskedAsync(FolderPageViewModel page)
    {
        await UntilAsync(() => page.NameQuestion is not null);
        return page.NameQuestion!;
    }

    private async Task<FilePlacesPageViewModel> PlacesAsync(IFileOps? files = null, ILibraryService? library = null)
    {
        var manager = Manager(files, library);

        _managers.Add(manager);
        _fixture.Fakes.Files = manager;
        _fixture.Fakes.FilePages = _iOS;
        _fixture.Fakes.UserDefaults.Saved = UserDefaults.Empty;
        await _fixture.ShowAsync();
        await _fixture.SelectAsync(FrameTabKind.Files);
        return (FilePlacesPageViewModel)_fixture.Frame.SelectedPages.Top;
    }

    private async Task<FolderPageViewModel> ImportedAsync(IFileOps? files = null, ILibraryService? library = null)
    {
        var places = await PlacesAsync(files, library);

        await TapAsync(places.Groups[0].Rows.Single(row => row.Name == "Imported"));
        return Top;
    }

    // Imported again, from the first page of the tab.
    private async Task<FolderPageViewModel> ImportedFromRootAsync()
    {
        var pages = _fixture.Frame.PagesOf(FrameTabKind.Files);
        pages.GoToRoot();
        var places = (FilePlacesPageViewModel)pages.Top;
        await places.Reading;
        await TapAsync(places.Groups[0].Rows.Single(row => row.Name == "Imported"));
        return Top;
    }

    private async Task<FolderPageViewModel> DriveAsync()
    {
        var places = await PlacesAsync();
        await TapAsync(places.Groups[0].Rows.Single(row => row.Name == "Drive C"));
        return Top;
    }

    // The folder of a title, from the first page of the tab, which may be shown already.
    private async Task<FolderPageViewModel> TitleAsync(string name)
    {
        if (_fixture.Fakes.Files is null)
        {
            await PlacesAsync();
        }

        var pages = _fixture.Frame.PagesOf(FrameTabKind.Files);
        pages.GoToRoot();
        var places = (FilePlacesPageViewModel)pages.Top;
        await places.Reading;
        await TapAsync(places.Groups[0].Rows[0]);
        await TapAsync(((FileTitlesPageViewModel)pages.Top).Groups[0].Rows.Single(row => row.Name == name));
        return Top;
    }
}
