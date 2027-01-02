// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.IO.Compression;
using Paneport.Core.Files;
using Paneport.Core.Receiving;
using Paneport.Core.Tests.Library;
using Paneport.Core.Tests.Receiving;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The sheet that adds a program (<c>docs/design/native-pages.md</c> section 12).</summary>
public sealed class AddingTests : IAsyncDisposable
{
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly FakeTimeProvider _time = new();
    private readonly SteamGameFixture _games;
    private readonly ShelfFixture _fixture = new();

    public AddingTests()
    {
        _games = new SteamGameFixture(receiver: Receiver);
        _fixture.Fakes.Games = _games.Games;
        _fixture.Fakes.ImportedTitles = _games.Workspace.Library;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private FileReceiver Phone => _games.Games.FileReceiver!;

    public async ValueTask DisposeAsync()
    {
        await Phone.DisposeAsync();
        _games.Dispose();
    }

    [Fact]
    public async Task TheRowThatReceivesSaysWhatOfAnUnfinishedTransferIsThere()
    {
        var adding = await OpenAsync();
        Assert.True(adding.CanReceive);
        Assert.Empty(adding.UnfinishedText);
        var sent = new Sent("Orchard", [Sent.File("game.exe", 1_000)]);
        using var computer = await ConnectAsync(adding);
        _ = await computer.NextAsync(sent, await computer.ListAsync(sent), 400);

        adding.CloseReceivingCommand.Execute(null);

        Assert.Null(adding.Receiving);
        const string Row = "Not complete: Orchard, 400 B of 1.0 KB";
        await ReceiverRig.UntilAsync(() => adding.UnfinishedText == Row);

        // The sheet says it from the start when it is opened again.
        _fixture.Shelf.CloseAddingCommand.Execute(null);
        Assert.Equal(Row, (await OpenAsync()).UnfinishedText);
    }

    [Fact]
    public async Task AFolderThatArrivesFromAComputerOpensThePageOfTheProgram()
    {
        // The files as a computer has them, taken from a folder that is then gone from the phone.
        var folder = _games.Workspace.InImport("Orchard", "clean");
        var sent = new Sent(
            "Orchard",
            [
                .. Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(path => new SentFile(
                    Path.GetRelativePath(folder, path).Replace('\\', '/'), File.ReadAllBytes(path), 1_000)),
            ]);
        Directory.Delete(folder, recursive: true);
        var adding = await OpenAsync();
        Assert.Empty(adding.Folders);
        var read = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        adding.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ImportViewModel.IsBusy) && !adding.IsBusy)
            {
                read.TrySetResult();
            }
        };
        using var computer = await ConnectAsync(adding);
        var page = adding.Receiving!;
        _ = await computer.FinishAsync(sent, await computer.ListAsync(sent));
        await ReceiverRig.UntilAsync(() => Phone.Server.Status.HasToldDone);

        // From here the sheet has its UI thread, as in the app: it lists the folders again after
        // the page is closed, beside the reading of the one that arrived.
        _dispatcher.KeepsAwaits = true;
        _time.Advance(TimeSpan.FromSeconds(1));
        new FakeUiThread(_dispatcher).RunUntil(
            () => read.Task.IsCompleted && adding.Rereading.IsCompleted, Token);

        Assert.Null(adding.Receiving);
        Assert.Equal("Orchard", page.Arrived!.Name);
        Assert.Equal("Orchard", Assert.Single(adding.Folders).Name);
        Assert.True(adding.HasCandidate);
        Assert.Equal(SyntheticFolderProgram, adding.SelectedProgram);
        Assert.Empty(adding.UnfinishedText);
        Assert.Equal(ReceiveServerState.Closed, Phone.Server.Status.State);
    }

    // The player closes the page as the bar is full, while the phone still moves the folder.
    [Fact]
    public async Task AFolderWhoseEndRanWhileThePageWasClosedIsListed()
    {
        var sent = new Sent("Orchard", [Sent.File("game.exe", 1_000)]);
        var adding = await OpenAsync();
        using var computer = await ConnectAsync(adding);
        var answer = await computer.ListAsync(sent);
        using var held = await _games.FileGate.EnterAsync(Token);
        var last = computer.NextAsync(sent, answer);
        await ReceiverRig.UntilAsync(() => Phone.Transfer.Status.IsEnding);

        adding.CloseReceivingCommand.Execute(null);

        Assert.Empty(adding.Folders);
        Assert.Equal(ReceiveTexts.Finishing, adding.UnfinishedText);
        held.Dispose();
        await adding.Rereading.WaitAsync(TimeSpan.FromSeconds(30), Token);
        Assert.Equal("Orchard", Assert.Single(adding.Folders).Name);
        Assert.False(adding.HasNoFolders);
        Assert.Empty(adding.UnfinishedText);

        // The server closed over the request, which gets no answer.
        _ = await Assert.ThrowsAsync<HttpRequestException>(() => last);
    }

    // The whole sheet was closed then, and another one opened. Its loading does not wait for the end.
    [Fact]
    public async Task ASheetThatIsOpenedWhileAnEndRunsListsTheFolderAfterwards()
    {
        var sent = new Sent("Orchard", [Sent.File("game.exe", 1_000)]);
        var first = await OpenAsync();
        using var computer = await ConnectAsync(first);
        var answer = await computer.ListAsync(sent);
        using var held = await _games.FileGate.EnterAsync(Token);
        var last = computer.NextAsync(sent, answer);
        await ReceiverRig.UntilAsync(() => Phone.Transfer.Status.IsEnding);
        _fixture.Shelf.CloseAddingCommand.Execute(null);

        var adding = await OpenAsync().WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.NotSame(first, adding);
        Assert.Empty(adding.Folders);
        Assert.Equal(ReceiveTexts.Finishing, adding.UnfinishedText);
        held.Dispose();
        await adding.Rereading.WaitAsync(TimeSpan.FromSeconds(30), Token);
        Assert.Equal(("Orchard", string.Empty), (Assert.Single(adding.Folders).Name, adding.UnfinishedText));
        _ = await Assert.ThrowsAsync<HttpRequestException>(() => last);
    }

    // The app's page did not look in time, so the sheet lists where the zip went.
    [Fact]
    public async Task AZipThatArrivedAsThePageWasClosedIsListed()
    {
        using var files = Files();
        _fixture.Fakes.Files = files;
        var sent = new Sent("Orchard.zip", [Sent.File("Orchard.zip", 1_000)], isZip: true);
        var adding = await OpenAsync();
        Assert.Empty(adding.Zips);
        using var computer = await ConnectAsync(adding);
        _ = await computer.FinishAsync(sent, await computer.ListAsync(sent));

        adding.CloseReceivingCommand.Execute(null);
        await adding.Rereading.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.Equal(("Orchard.zip", string.Empty), (Assert.Single(adding.Zips).Name, adding.UnfinishedText));
        Assert.Empty(adding.Folders);
        _fixture.Shelf.CloseAddingCommand.Execute(null);
        Assert.Equal("Orchard.zip", Assert.Single((await OpenAsync()).Zips).Name);
    }

    [Fact]
    public async Task AZipThatArrivesIsUnpackedAndBecomesThePageOfTheProgram()
    {
        using var files = Files();
        _fixture.Fakes.Files = files;
        var zip = ZipInImport();
        var sent = new Sent("Orchard.zip", [new SentFile("Orchard.zip", File.ReadAllBytes(zip), 1_000)], isZip: true);
        File.Delete(zip);
        var adding = await OpenAsync();
        using var computer = await ConnectAsync(adding);
        _ = await computer.FinishAsync(sent, await computer.ListAsync(sent));
        await ReceiverRig.UntilAsync(() => Phone.Server.Status.HasToldDone);

        _dispatcher.KeepsAwaits = true;
        _time.Advance(TimeSpan.FromSeconds(1));
        var ui = new FakeUiThread(_dispatcher);
        ui.RunUntil(() => adding.Unzipping is { Step: UnzipStep.Ready }, Token);

        // The page of the zip is there alone, and the sheet lists it below.
        Assert.Null(adding.Receiving);
        Assert.Equal("Orchard.zip", adding.Unzipping!.Name);
        _ = ui.Begin(() =>
        {
            adding.Unzipping.Button!.Command.Execute(null);
            return Task.CompletedTask;
        });
        ui.RunUntil(() => adding.HasCandidate && !adding.IsBusy && adding.Rereading.IsCompleted, Token);

        Assert.Null(adding.Unzipping);
        Assert.Equal(("Orchard", SyntheticFolderProgram), (Assert.Single(adding.Folders).Name, adding.SelectedProgram));
        Assert.Empty(adding.Zips);
        Assert.False(File.Exists(zip));
    }

    [Fact]
    public async Task NothingClosesTheSheetWhileAZipIsUnpacked()
    {
        using var files = Files();
        _fixture.Fakes.Files = files;
        _ = ZipInImport();
        var adding = await OpenAsync();
        _dispatcher.KeepsAwaits = true;
        var ui = new FakeUiThread(_dispatcher);
        _ = ui.Begin(() =>
        {
            adding.UnzipCommand.Execute(Assert.Single(adding.Zips));
            return Task.CompletedTask;
        });
        var page = adding.Unzipping!;
        var held = new List<bool>();
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(UnzipViewModel.Step) && page.IsUnpacking)
            {
                _fixture.Shelf.CloseAddingCommand.Execute(null);
                adding.CloseUnzippingCommand.Execute(null);
                held.Add(adding.IsAtWork && _fixture.Shelf.Adding == adding && adding.Unzipping == page);
            }
        };
        ui.RunUntil(() => page.Step == UnzipStep.Ready, Token);

        // One page at a time.
        adding.ReceiveCommand.Execute(null);
        Assert.Null(adding.Receiving);
        _ = ui.Begin(() =>
        {
            page.Button!.Command.Execute(null);
            return Task.CompletedTask;
        });
        ui.RunUntil(() => adding.HasCandidate && !adding.IsBusy, Token);

        Assert.Equal([true], held);
        _fixture.Shelf.CloseAddingCommand.Execute(null);
        Assert.Null(_fixture.Shelf.Adding);
    }

    [Fact]
    public async Task ThePageOfAZipClosesAndGoesWithTheSheet()
    {
        using var files = Files();
        _fixture.Fakes.Files = files;
        _ = ZipInImport();
        var adding = await OpenAsync();
        var zip = Assert.Single(adding.Zips);

        adding.UnzipCommand.Execute(zip);
        Assert.NotNull(adding.Unzipping);
        adding.Unzipping.LeaveCommand.Execute(null);
        Assert.Null(adding.Unzipping);
        Assert.Single(adding.Zips);

        adding.UnzipCommand.Execute(zip);
        _fixture.Shelf.CloseAddingCommand.Execute(null);
        Assert.Equal((null, null), (_fixture.Shelf.Adding, adding.Unzipping));
    }

    [Fact]
    public async Task WithoutAFileManagerNoZipIsListed()
    {
        _ = ZipInImport();

        var adding = await OpenAsync();

        Assert.False(adding.CanUnzip);
        Assert.Empty(adding.Zips);
    }

    [Fact]
    public async Task ClosingTheSheetClosesTheServer()
    {
        var adding = await OpenAsync();
        using var computer = await ConnectAsync(adding);
        Assert.Equal(ReceiveServerState.Connected, Phone.Server.Status.State);

        _fixture.Shelf.CloseAddingCommand.Execute(null);

        Assert.Null(_fixture.Shelf.Adding);
        Assert.Null(adding.Receiving);
        Assert.Equal(ReceiveServerState.Closed, Phone.Server.Status.State);
    }

    [Fact]
    public async Task TheSheetOpensOnceAndClosesAndForgetsTheFolder()
    {
        var adding = await OpenWithFolderAsync();
        await _fixture.Shelf.AddFromFileCommand.ExecuteAsync(null);
        Assert.Same(adding, _fixture.Shelf.Adding);
        Assert.Same(_fixture.Shelf, _fixture.Frame.SelectedPages.Top);

        _fixture.Shelf.CloseAddingCommand.Execute(null);

        Assert.Null(_fixture.Shelf.Adding);
        Assert.False(adding.HasCandidate);
    }

    [Fact]
    public async Task AFolderThatIsStillReadWhenTheSheetClosesIsNotKept()
    {
        _games.Workspace.InImport("Orchard", "clean");
        await _fixture.ShowAsync();
        await _fixture.Shelf.AddFromFileCommand.ExecuteAsync(null);
        var adding = _fixture.Shelf.Adding!;
        adding.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ImportViewModel.IsBusy) && adding.IsBusy)
            {
                _fixture.Shelf.CloseAddingCommand.Execute(null);
            }
        };

        await adding.ChooseCommand.ExecuteAsync(Assert.Single(adding.Folders));

        Assert.Null(_fixture.Shelf.Adding);
        Assert.False(adding.HasCandidate);
    }

    [Fact]
    public async Task AChosenFolderHasTheLikelyProgramChosenAndSaysWhatTheImportDoes()
    {
        var adding = await OpenWithFolderAsync();

        Assert.Equal(2, adding.Programs.Count);
        Assert.Equal((SyntheticFolderProgram, SyntheticFolderProgram), (adding.LikelyProgram, adding.SelectedProgram));
        Assert.EndsWith(" KB", adding.SizeText, StringComparison.Ordinal);
        Assert.EndsWith(" TB", adding.FreeSpaceText, StringComparison.Ordinal);
        Assert.Equal("The files are moved into the library.", adding.WayText);
    }

    [Fact]
    public async Task TheSheetStaysWhileTheFilesAreCopiedAndThenTheNewProgramsPageOpens()
    {
        var adding = await OpenWithFolderAsync();
        var heldWhileCopying = false;
        adding.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ImportViewModel.IsImporting) && adding.IsImporting)
            {
                _fixture.Shelf.CloseAddingCommand.Execute(null);
                heldWhileCopying = _fixture.Shelf.Adding is not null;
            }
        };
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _fixture.Frame.SelectedPages.TopChanged += (_, _) => opened.TrySetResult();

        await adding.ImportCommand.ExecuteAsync(null);
        await opened.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.True(heldWhileCopying);
        Assert.Null(_fixture.Shelf.Adding);
        Assert.Equal(["Orchard"], _fixture.OnDevice);
        Assert.Equal("Orchard", _fixture.Frame.SelectedPages.Top.Header);
        Assert.NotSame(_fixture.Shelf, _fixture.Frame.SelectedPages.Top);
    }

    [Fact]
    public async Task AFailedImportStaysInTheSheetWithItsMessage()
    {
        var adding = await OpenWithFolderAsync();
        Directory.Delete(Path.Combine(_games.Workspace.Importer.ImportFolder, "Orchard"), recursive: true);

        await adding.ImportCommand.ExecuteAsync(null);

        Assert.Same(adding, _fixture.Shelf.Adding);
        Assert.NotEmpty(adding.Message);
        Assert.False(adding.IsImporting);
    }

    private const string SyntheticFolderProgram = "game.exe";

    private FileReceiver Receiver(ImportWorkspace workspace, FileWorkGate gate) => new(
        new FileReceiverOptions
        {
            ContainerRoot = workspace.Root,
            Storage = workspace.Storage,
            Gate = gate,
            GameRuns = () => false,
            FreeBytes = _ => null,
            Address = new ReceiverRig.FakeAddress { Current = ReceiverRig.Own },
            Dispatcher = _dispatcher,
            Time = _time,
            Log = workspace.Log,
            Ports = [0],
        });

    // The file manager over the container of the sheet, which unpacks a zip and deletes it.
    private FileManager Files() => new(new FileManagerOptions
    {
        ContainerRoot = _games.Workspace.Root,
        Storage = _games.Workspace.Storage,
        AddedTitles = _games.Workspace.Library,
        AddedFolderOf = id => Path.Combine(_games.Workspace.Root, id.ToString()),
        GameRuns = () => false,
        Gate = _games.FileGate,
        FreeBytes = _ => null,
        Log = _games.Workspace.Log,
    });

    // The game of the other tests as a zip in the Import folder, and not as a folder.
    private string ZipInImport()
    {
        var folder = _games.Workspace.InImport("Orchard", "clean");
        ZipFile.CreateFromDirectory(folder, folder + ".zip", CompressionLevel.Fastest, includeBaseDirectory: true);
        Directory.Delete(folder, recursive: true);
        return folder + ".zip";
    }

    private async Task<ImportViewModel> OpenAsync()
    {
        await _fixture.ShowAsync();
        await _fixture.Shelf.AddFromFileCommand.ExecuteAsync(null);
        return _fixture.Shelf.Adding!;
    }

    // Opens the page of the sheet that receives, and connects a computer to it.
    private async Task<PageSender> ConnectAsync(ImportViewModel adding)
    {
        adding.ReceiveCommand.Execute(null);
        var page = adding.Receiving!;
        await ReceiverRig.UntilAsync(() =>
        {
            _dispatcher.RunPending();
            return page.Step == ReceiveStep.Waiting;
        });
        var computer = new PageSender(page.Address);
        var answer = await computer.TypeAsync(page.Code);
        Assert.Equal("choose", answer.Step);
        return computer;
    }

    // The shelf with the sheet open over a folder that holds the game and its uninstaller.
    private async Task<ImportViewModel> OpenWithFolderAsync()
    {
        var folder = _games.Workspace.InImport("Orchard", "clean");
        File.Copy(Path.Combine(folder, SyntheticFolderProgram), Path.Combine(folder, "unins000.exe"));
        await _fixture.ShowAsync();
        await _fixture.Shelf.AddFromFileCommand.ExecuteAsync(null);
        var adding = _fixture.Shelf.Adding!;
        await adding.ChooseCommand.ExecuteAsync(Assert.Single(adding.Folders));
        return adding;
    }
}
