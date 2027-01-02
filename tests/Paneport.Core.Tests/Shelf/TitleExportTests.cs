// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Saves;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Tests.Controls;
using Paneport.Core.Tests.Saves;
using Paneport.Core.Tests.SteamLibraryPages;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

// The export before a removal, on the native page of an added program and of a Steam title
// (docs/design/save-export.md section 9.4), over a fake exporter.
public sealed class TitleExportTests : IDisposable
{
    private const uint AppId = SteamSamples.FirstId;
    private const string AddedName = "Orchard";
    private const string SteamName = "Lantern Test App";

    private const string Copying = "Copying the saves.";
    private const string Exported =
        "Exported 1 folder: 3 files, 1.5 KB. Open the Files app and look in Paneport, in the Saves folder.";

    private readonly SteamGameFixture _games = new();
    private readonly SteamPageFixture _steam = new();
    private readonly FakeNavigator _navigator = new();
    private readonly FakeSaveExporter _exporter = new() { Holds = true };
    private SavesSection _saves;
    private TitleId _id = TitleId.Steam(AppId);

    public TitleExportTests()
    {
        _saves = new SavesSection(_exporter, _games.Fakes.Log);

        // The title's own folder, as the export of one title makes it.
        _exporter.Result = new SaveExportResult(
            [new ExportedSaves(AddedName, "Orchard-20261115T120000Z", 3, 1500) { IsTitleFolder = true }], 0);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _games.Dispose();

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    public async Task TheQuestionHasTheExportAboveTheOthers(bool added, bool hasOwnFiles, bool hasPresets)
    {
        await PrepareAsync(added, hasOwnFiles);
        if (hasPresets)
        {
            await _games.Workspace.Presets.SaveAsync(
                new(ControlPresetNames.NewOwn(), _id, TestPresets.Orchard), Token);
        }

        var page = await OpenAsync(added);
        var question = Ask(page);

        // A Steam title's control presets stay.
        var presets = hasPresets && added ? "Control presets made only for it are deleted too. " : string.Empty;
        var text = hasOwnFiles
            ? "Its files are deleted, and so are saves inside its folder. It also has Windows files of its own, about "
                + "700 MB, which can hold saves too. Of its Windows files, an export takes only the user folder, the "
                + "registry and the shared folders. "
                + $"{presets}What is deleted cannot be brought back."
            : $"Its files are deleted, and so are saves inside its folder. Saves in the Windows files stay. {presets}"
                .TrimEnd();
        Assert.Equal(text, question.Text);
        Assert.Equal(
            ("Cancel", "Export saves first", hasOwnFiles ? "Remove only the game" : null,
                hasOwnFiles ? "Remove its Windows files too" : "Remove"),
            (question.NoText, question.FirstText, question.OtherText, question.YesText));
        Assert.NotNull(question.First);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithoutAnExporterTheQuestionIsTodays(bool added)
    {
        await PrepareAsync(added, hasOwnFiles: true);
        _saves = new SavesSection(null, _games.Fakes.Log);
        var page = await OpenAsync(added);

        var question = Ask(page);

        Assert.Equal((null, null), (question.FirstText, question.First));
        Assert.Equal(
            $"{TitlePageTexts.RemoveExplainedWithOwnFiles} {TitlePageTexts.NothingComesBack}", question.Text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheExportRunsOnThePageAndRemovesNothing(bool added)
    {
        var save = await PrepareAsync(added, hasOwnFiles: true);
        _exporter.Steps = [new SaveExportProgress(1, 2)];
        var page = await OpenAsync(added);
        var line = page.Line;

        Export(Ask(page));

        Assert.Null(page.Question);
        Assert.Equal([_id], _exporter.Asked);
        Assert.Equal((Above(Copying, line), 0.5, true), (page.Line, page.Progress, page.CanAct));

        await ReleaseAsync();

        Assert.Equal((Above(Made(added), line), null, true), (page.Line, page.Progress, page.CanAct));
        AssertStillThere(added, save);
    }

    [Theory]
    [InlineData(true, "cancelled", "The export was cancelled. Nothing was added to the Saves folder.")]
    [InlineData(false, "cancelled", "The export was cancelled. Nothing was added to the Saves folder.")]
    [InlineData(true, "no space", "There is not enough free space to export the saves.")]
    [InlineData(false, "no space", "There is not enough free space to export the saves.")]
    [InlineData(true, "failed", "The saves could not be exported (IOException).")]
    [InlineData(false, "failed", "The saves could not be exported (IOException).")]
    public async Task ACancelledAndAFailedExportSaySo(bool added, string how, string said)
    {
        var save = await PrepareAsync(added, hasOwnFiles: true);
        _exporter.Failure = how switch
        {
            "no space" => new SaveExportException(SaveTexts.NotEnoughSpace),
            "failed" => new IOException("private"),
            _ => null,
        };
        var page = await OpenAsync(added);
        var line = page.Line;

        Export(Ask(page));
        if (how == "cancelled")
        {
            _saves.ExportCancelCommand.Execute(null);
            await EndAsync();
        }
        else
        {
            await ReleaseAsync();
        }

        Assert.Equal((Above(said, line), null, true), (page.Line, page.Progress, page.CanAct));
        AssertStillThere(added, save);
    }

    [Theory]
    [InlineData(
        true,
        "There is nothing to export. Paneport found nothing new in this game's folder. "
        + "Saves that were there when you added the game are not exported. You can share them from the Files page.")]
    [InlineData(false, "There is nothing to export. Paneport found nothing new in this game's folder.")]
    public async Task NothingFoundIsSaid(bool added, string said)
    {
        await PrepareAsync(added, hasOwnFiles: false);
        _exporter.Result = new SaveExportResult([], 0);
        var page = await OpenAsync(added);
        var line = page.Line;

        Export(Ask(page));
        await ReleaseAsync();

        Assert.Equal(Above(said, line), page.Line);
    }

    // The section outlives the page, so a new page of the title shows the export from its first moment.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnExportThatRunsIsFoundAgain(bool added)
    {
        await PrepareAsync(added, hasOwnFiles: false);
        _exporter.Steps = [new SaveExportProgress(1, 4)];
        var left = await OpenAsync(added);
        var line = left.Line;
        Export(Ask(left));
        left.NotifyHidden();
        var events = 0;
        left.PropertyChanged += (_, _) => events++;

        var page = await OpenAsync(added);

        Assert.Equal((Above(Copying, line), 0.25), (page.Line, page.Progress));
        await ReleaseAsync();
        Assert.Equal((Above(Made(added), line), null), (page.Line, page.Progress));
        Assert.Equal(0, events);

        // The page that was left, when it comes back and has read the title again.
        left.NotifyShown();
        await left.Reload.WaitAsync(Token);
        _steam.Dispatcher.RunPending();
        _games.Dispatcher.RunPending();
        Assert.Equal((Above(Made(added), line), null), (left.Line, left.Progress));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task AnotherTitlesExportDoesNotShow(bool added, bool everything)
    {
        await PrepareAsync(added, hasOwnFiles: false);
        _exporter.Steps = [new SaveExportProgress(1, 2)];
        var page = await OpenAsync(added);
        var line = page.Line;

        Start(everything ? null : TitleId.Local("elsewhere"));

        Assert.Equal((line, null), (page.Line, page.Progress));
        await ReleaseAsync();
        Assert.Equal((line, null), (page.Line, page.Progress));
    }

    [Theory]
    [InlineData(true, "this", false)]
    [InlineData(false, "this", false)]
    [InlineData(true, "another", false)]
    [InlineData(false, "another", false)]
    [InlineData(true, "everything", false)]
    [InlineData(false, "everything", false)]
    [InlineData(true, "this", true)]
    [InlineData(false, "this", true)]
    public async Task WhileAnExportRunsTheRemovalAsksNothing(bool added, string whose, bool away)
    {
        await PrepareAsync(added, hasOwnFiles: false);
        var page = await OpenAsync(added);
        Start(whose switch
        {
            "this" => _id,
            "another" => TitleId.Local("elsewhere"),
            _ => null,
        });

        page.Menu[^1][^1].Command.Execute(null);

        Assert.Null(page.Question);
        Assert.Contains(TitleTexts.FilesAreRead, page.Line, StringComparison.Ordinal);

        if (away)
        {
            page.NotifyHidden();
        }

        await ReleaseAsync();
        if (away)
        {
            page.NotifyShown();
        }

        Assert.DoesNotContain(TitleTexts.FilesAreRead, page.Line, StringComparison.Ordinal);
        Assert.NotNull(Ask(page).First);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnotherAnswerStaysWhenAnExportEnds(bool added)
    {
        await PrepareAsync(added, hasOwnFiles: true);
        var page = await OpenAsync(added);
        string answer;
        if (added)
        {
            // The Windows files cannot be set aside, so the title stays and the page says why.
            _games.Prefixes.Files = _games.Remover(new WatchedPrefixFiles(failMove: 1));
            answer = TitleTexts.CouldNotRemove(nameof(ImportException));
        }
        else
        {
            // The title stays after its Windows files have gone.
            _steam.Library.RemoveFailure = new IOException("private");
            answer = TitleTexts.OnlyWindowsFilesRemoved;
        }

        await RunAsync(Ask(page).Yes);
        Assert.Equal(answer, page.Line);

        Start(TitleId.Local("elsewhere"));
        await ReleaseAsync();
        page.NotifyHidden();
        page.NotifyShown();

        Assert.Equal(answer, page.Line);
    }

    // The app forgets the result when a game is played: over the section that the app makes, with its own
    // launch flow. An export that ends while the game runs is forgotten when the game ends.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AResultFromBeforeAGameWasPlayedIsGone(bool added)
    {
        await PrepareAsync(added, hasOwnFiles: false);
        _games.Fakes.Games = _games.Games;
        _games.Fakes.SaveExporter = _exporter;
        _saves = _games.Fakes.ToAppServices().Saves;
        var page = await OpenAsync(added);
        Export(Ask(page));
        await ReleaseAsync();
        Assert.Contains(Exported, page.Line, StringComparison.Ordinal);

        await _games.Controller.LaunchAsync(_id, Token);
        Assert.Equal(GameLaunchPhase.Running, _games.Controller.Phase);

        Assert.Equal(string.Empty, _saves.Message);
        Assert.DoesNotContain(Exported, page.Line, StringComparison.Ordinal);

        // The fake export is released already, so this one ends at once.
        Start(_id);
        await EndAsync();
        Assert.StartsWith(Exported, _saves.Message, StringComparison.Ordinal);

        _games.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, _games.Session.Process, 0));
        _games.Dispatcher.RunPending();
        _steam.Dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _games.Controller.Phase);
        Assert.Equal(string.Empty, _saves.Message);
        Assert.DoesNotContain(Exported, page.Line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheExportOfAQuestionThatStoodDoesNotCancelTheOneThatRuns(bool added)
    {
        await PrepareAsync(added, hasOwnFiles: false);
        var page = await OpenAsync(added);
        var question = Ask(page);
        Start(null);

        Export(question);

        Assert.Equal([null], _exporter.Asked);
        Assert.False(_saves.ExportCommand.ExecutionTask!.IsCompleted);
        Assert.Null(page.Question);
        Assert.Contains(TitleTexts.FilesAreRead, page.Line, StringComparison.Ordinal);

        await ReleaseAsync();

        Assert.Equal(Exported, _saves.Message);
        Assert.DoesNotContain(TitleTexts.FilesAreRead, page.Line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AfterTheExportTheTitleCanBeRemoved(bool added)
    {
        await PrepareAsync(added, hasOwnFiles: true);
        var page = await OpenAsync(added);
        Export(Ask(page));
        await ReleaseAsync();
        _games.Prefixes.DeletionGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var removal = RunAsync(Ask(page).Yes);
        Assert.Equal(TitleTexts.Removing, page.Line);
        _games.Prefixes.DeletionGate.SetResult();
        await removal;

        if (added)
        {
            Assert.Same(page, Assert.Single(_navigator.Left));
        }
        else
        {
            Assert.Equal([$"remove {AppId}"], _steam.Library.Calls);
            _steam.Publish(SteamSamples.State([SteamSamples.Owned(AppId, SteamName)]));
            Assert.Equal(TitleAction.Download, page.Action);
        }

        Assert.DoesNotContain(Exported, page.Line, StringComparison.Ordinal);
    }

    // What the title's own export says once it has made its folder.
    private static string Made(bool added) => added
        ? Exported + " Saves that were there when you added the game are not exported. You can share them from the "
            + "Files page."
        : Exported;

    private static string Above(string first, string line) =>
        line.Length == 0 ? first : first + Environment.NewLine + line;

    private static Task RunAsync(System.Windows.Input.ICommand command) =>
        ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)command).ExecuteAsync(null);

    private static TitleQuestion Ask(TitlePageViewModel page)
    {
        page.Menu[^1][^1].Command.Execute(null);
        return Assert.IsType<TitleQuestion>(page.Question);
    }

    // The export's progress and end come to the context that started it; here they arrive at once.
    private static void Inline(Action start)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new InlineContext());
        try
        {
            start();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private static void Export(TitleQuestion question) => Inline(() => question.First!.Execute(null));

    private void Start(TitleId? title) => Inline(() => _saves.ExportCommand.Execute(title));

    private Task EndAsync() => _saves.ExportCommand.ExecutionTask!.WaitAsync(Token);

    private Task ReleaseAsync()
    {
        _exporter.Release();
        return EndAsync();
    }

    // Puts the title on the device and gives its identity to _id. With Windows files of its own, the path of a
    // save in them is returned.
    private async Task<string?> PrepareAsync(bool added, bool hasOwnFiles)
    {
        if (added)
        {
            _id = await _games.Workspace.ImportAsync(AddedName, "clean");
        }
        else
        {
            await _games.Files.DirectAsync(AppId);
            await _games.PrepareDirectAsync(AppId);
            _steam.Library.Publish(SteamSamples.State([SteamSamples.Installed(AppId, SteamName)]));
        }

        return hasOwnFiles ? _games.AddOwnFiles(_id) : null;
    }

    private void AssertStillThere(bool added, string? save)
    {
        Assert.True(File.Exists(save));
        Assert.Empty(_steam.Library.Calls);
        Assert.Empty(_navigator.Left);
        if (added)
        {
            Assert.True(Directory.Exists(_games.Workspace.Importer.InstallFolderOf(_id)));
        }
    }

    private async Task<TitlePageViewModel> OpenAsync(bool added)
    {
        var log = _games.Fakes.Log;
        var developer = new DeveloperMode(_games.Fakes.Settings, log);
        if (added)
        {
            var title = new Title(_id, AddedName, InstallState.Installed, LaunchPath.Unclassified);
            var model = new TitleDetailsViewModel(new TitleViewModel(title), log, _games.Games, _navigator)
            {
                Saves = _saves,
            };
            var page = new TitlePageViewModel(
                _id, AddedName, new AddedTitleSide(model), null, developer, _navigator, log);
            page.NotifyShown();
            await page.LoadAsync(Token);
            await model.FilesCheck;
            return page;
        }

        var services = new SteamLibraryServices(_steam.Library, _steam.Dispatcher, _games.Files.Database, _steam.Time)
        {
            Classification = new FakeSteamClassification(),
            Games = _games.Games,
        };
        var steam = new SteamTitleDetailsViewModel(AppId, SteamName, services, log, _navigator, session: _steam.Steam)
        {
            Saves = _saves,
        };
        var side = new SteamTitleSide(
            steam, services, () => { }, _ => Task.CompletedTask, () => Task.CompletedTask);
        var shown = new TitlePageViewModel(_id, SteamName, side, null, developer, _navigator, log);
        shown.NotifyShown();

        // Without a UI thread the read that showing started and the load's own read would run side by side.
        await steam.ShownRead.WaitAsync(Token);
        await shown.LoadAsync(Token);
        await shown.OpenCheck;
        _steam.Dispatcher.RunPending();
        _games.Dispatcher.RunPending();
        return shown;
    }

    private sealed class InlineContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => d(state);
    }
}
