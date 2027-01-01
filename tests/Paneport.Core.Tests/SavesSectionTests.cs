// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Saves;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests;

// S7.0.2: the Game saves section of Settings over a fake exporter. The exporter's own work is tested
// against real folders in SaveExporterTests.
public sealed class SavesSectionTests
{
    private const string Where = "Open the Files app and look in Paneport, in the Saves folder.";

    [Fact]
    public async Task TheNoticeIsAlwaysThereAndTheExportNeedsAnExporter()
    {
        var without = new SavesSection(null, new RecordingLog());
        var with = new SavesSection(new FakeSaveExporter(), new RecordingLog());

        await without.ExportCommand.ExecuteAsync(null);

        Assert.Equal("Game saves", without.Heading);
        Assert.Contains("are not backed up", without.NoticeText, StringComparison.Ordinal);
        Assert.Equal(without.NoticeText, with.NoticeText);
        Assert.Contains("Saves folder", with.ExportText, StringComparison.Ordinal);
        Assert.EndsWith("such as those in a game's own folder or in the registry.", with.ExportText, StringComparison.Ordinal);
        Assert.False(without.OffersExport);
        Assert.True(with.OffersExport);
        Assert.Equal(string.Empty, without.Message);
        Assert.False(without.IsBusy);
    }

    [Fact]
    public async Task AnExportShowsWhatItMadeAndWhereToFindIt()
    {
        var exporter = new FakeSaveExporter
        {
            Result = new SaveExportResult(
                [new ExportedSaves("shared", "shared-20261115T120000Z", 100, 3_000_000), new ExportedSaves("steam-480", "steam-480-20261115T120000Z", 33, 1_200_000)],
                0),
        };
        var section = new SavesSection(exporter, new RecordingLog());

        await section.ExportCommand.ExecuteAsync(null);

        Assert.Equal($"Exported 2 folders: 133 files, 4.2 MB. {Where}", section.Message);
        Assert.Equal(1, section.Progress);
        Assert.False(section.IsBusy);
        Assert.Equal(1, exporter.Calls);
    }

    [Fact]
    public async Task OneFolderOneFileAndLinksThatWereLeftOutAreWordedForTheirNumber()
    {
        var exporter = new FakeSaveExporter { Result = new SaveExportResult([new ExportedSaves("shared", "shared-1", 1, 12)], 1) };
        var section = new SavesSection(exporter, new RecordingLog());

        await section.ExportCommand.ExecuteAsync(null);
        Assert.Equal($"Exported 1 folder: 1 file, 12 B. {Where} 1 link was not copied.", section.Message);

        exporter.Result = exporter.Result with { SkippedLinks = 3 };
        await section.ExportCommand.ExecuteAsync(null);
        Assert.Equal($"Exported 1 folder: 1 file, 12 B. {Where} 3 links were not copied.", section.Message);
    }

    [Fact]
    public async Task WithoutAUserFolderTheExportSaysThereIsNothingToExport()
    {
        var section = new SavesSection(new FakeSaveExporter { Result = new SaveExportResult([], 0) }, new RecordingLog());

        await section.ExportCommand.ExecuteAsync(null);

        Assert.Equal("There are no game saves to export yet.", section.Message);
        Assert.False(section.IsBusy);
    }

    [Fact]
    public async Task ARefusalShowsItsOwnMessage()
    {
        var failure = new SaveExportException("There is not enough free space to export the saves.");
        var section = new SavesSection(new FakeSaveExporter { Failure = failure }, new RecordingLog());

        await section.ExportCommand.ExecuteAsync(null);

        Assert.Equal(failure.Message, section.Message);
        Assert.Equal(0, section.Progress);
        Assert.False(section.IsBusy);
        Assert.True(section.ExportCommand.CanExecute(null));
    }

    [Fact]
    public async Task AFileFailureShowsAndLogsOnlyTheTypeOfTheException()
    {
        var log = new RecordingLog();
        var exporter = new FakeSaveExporter { Failure = new IOException("The message of the file system.") };
        var section = new SavesSection(exporter, log);

        await section.ExportCommand.ExecuteAsync(null);

        Assert.Equal("The saves could not be exported (IOException).", section.Message);
        var line = Assert.Single(log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Contains("IOException", line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("file system", line.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnyOtherFailureShowsAGenericMessageAndLogsOnlyItsType()
    {
        var log = new RecordingLog();
        var exporter = new FakeSaveExporter { Failure = new InvalidOperationException("The message of the exporter.") };
        var section = new SavesSection(exporter, log);

        // The command does not throw: the section is the last that could catch it.
        await section.ExportCommand.ExecuteAsync(null);

        Assert.Equal("The saves could not be exported.", section.Message);
        Assert.Equal(0, section.Progress);
        Assert.False(section.IsBusy);
        Assert.True(section.ExportCommand.CanExecute(null));
        var line = Assert.Single(log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Contains("InvalidOperationException", line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("message of the exporter", line.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACancellationThatTheSectionDidNotAskForIsAFailure()
    {
        var log = new RecordingLog();
        var exporter = new FakeSaveExporter { Failure = new TaskCanceledException("The message of the exporter.") };
        var section = new SavesSection(exporter, log);

        await section.ExportCommand.ExecuteAsync(null);

        Assert.Equal("The saves could not be exported.", section.Message);
        Assert.False(section.IsBusy);
        Assert.Contains("TaskCanceledException", Assert.Single(log.Lines).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhileAnExportRunsTheButtonWaitsAndCancelStopsItWithNothingAdded()
    {
        var exporter = new FakeSaveExporter { Holds = true, Steps = [new SaveExportProgress(50, 100)] };
        var section = new SavesSection(exporter, new RecordingLog());
        var previous = SynchronizationContext.Current;

        // The progress is posted to the thread that asked for the export; here it runs at once.
        SynchronizationContext.SetSynchronizationContext(new InlineContext());
        try
        {
            var running = section.ExportCommand.ExecuteAsync(null);

            Assert.True(section.IsBusy);
            Assert.Equal("Copying the saves.", section.Message);
            Assert.Equal(0.5, section.Progress);
            Assert.False(section.ExportCommand.CanExecute(null));

            section.ExportCancelCommand.Execute(null);
            await running;
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        Assert.False(section.IsBusy);
        Assert.Equal(0, section.Progress);
        Assert.Equal("The export was cancelled. Nothing was added to the Saves folder.", section.Message);
        Assert.True(section.ExportCommand.CanExecute(null));
    }

    [Fact]
    public async Task AnExportOfNoBytesCountsAsDoneAndTheButtonWorksAgain()
    {
        var exporter = new FakeSaveExporter { Steps = [new SaveExportProgress(0, 0)] };
        var section = new SavesSection(exporter, new RecordingLog());

        await section.ExportCommand.ExecuteAsync(null);
        await section.ExportCommand.ExecuteAsync(null);

        Assert.Equal(1, section.Progress);
        Assert.Equal(2, exporter.Calls);
    }

    // The settings show it while it runs, and its result is the title's alone.
    [Fact]
    public async Task AnExportOfOneTitleBelongsToTheTitle()
    {
        var title = TitleId.Steam(4_100_000_100);
        var exporter = new FakeSaveExporter { Holds = true };
        var section = new SavesSection(exporter, new RecordingLog());

        var running = section.ExportCommand.ExecuteAsync(title);

        Assert.Equal((title, true, "Copying the saves."), (section.Title, section.IsBusy, section.SettingsMessage));
        Assert.Equal((false, false), (section.ExportCommand.CanExecute(title), section.ExportCommand.CanExecute(null)));

        section.ExportCancelCommand.Execute(null);
        await running;

        Assert.Equal(title, section.Title);
        Assert.Equal("The export was cancelled. Nothing was added to the Saves folder.", section.Message);
        Assert.Equal(string.Empty, section.SettingsMessage);

        exporter.Holds = false;
        await section.ExportCommand.ExecuteAsync(null);

        Assert.Null(section.Title);
        Assert.Equal([title, null], exporter.Asked);
        Assert.Equal(section.Message, section.SettingsMessage);
        Assert.StartsWith("Exported 1 folder", section.SettingsMessage, StringComparison.Ordinal);
    }

    private sealed class InlineContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => d(state);
    }
}
