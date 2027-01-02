// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Saves;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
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
        Assert.Equal(
            "Export copies what your games saved, in the Windows user folder, in their own folders, in the registry and "
            + "in the shared folders of Windows, to the Saves folder of Paneport in the Files app. A copy there can go "
            + "into your device backup, or you can move it elsewhere. Saves in other places are not copied. Saves that "
            + "were already in a game's folder when you added it are not copied either. An export can also hold the "
            + "sign-in of another game launcher, so do not give the whole folder to others.",
            with.ExportText);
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

    // Only a game that was added can have saves that came with it.
    [Theory]
    [InlineData(
        TitleSource.Steam,
        "There is nothing to export. Paneport found nothing new in this game's folder.",
        "没有可以导出的。这个游戏的文件夹里没有找到新的文件。")]
    [InlineData(
        TitleSource.Local,
        "There is nothing to export. Paneport found nothing new in this game's folder. "
        + "Saves that were there when you added the game are not exported. You can share them from the Files page.",
        "没有可以导出的。这个游戏的文件夹里没有找到新的文件。添加游戏时就在里面的存档不会导出，可以在“文件”页里自己共享出来。")]
    public async Task AnExportOfOneTitleThatFoundNothingSaysSo(TitleSource source, string english, string chinese)
    {
        var title = source == TitleSource.Steam ? TitleId.Steam(4_100_000_100) : TitleId.Local("tin-kettle");
        var section = new SavesSection(new FakeSaveExporter { Result = new SaveExportResult([], 0) }, new RecordingLog());

        await section.ExportCommand.ExecuteAsync(title);
        Assert.Equal(english, section.Message);

        using (EnglishTexts.Chinese())
        {
            await section.ExportCommand.ExecuteAsync(title);
            Assert.Equal(chinese, section.Message);
        }
    }

    // The saves that came with an added game are not among the files, so its export says so also where it copied
    // some. Not where the folder could not be told apart, where nothing of it was taken.
    [Theory]
    [InlineData(TitleSource.Local, true, false, true)]
    [InlineData(TitleSource.Local, false, false, true)]
    [InlineData(TitleSource.Local, true, true, false)]
    [InlineData(TitleSource.Steam, true, false, false)]
    [InlineData(null, true, false, false)]
    public async Task TheExportOfAnAddedGameAlwaysSaysThatOldSavesStay(
        TitleSource? source, bool hasFolder, bool unknown, bool said)
    {
        var export = new ExportedSaves("Orchard", "Orchard-1", 2, 45) { IsTitleFolder = true };
        var result = new SaveExportResult(hasFolder ? [export] : [], 0)
        {
            UnknownTitles = unknown ? ["Orchard"] : [],
        };
        var title = source switch
        {
            TitleSource.Local => TitleId.Local("orchard"),
            TitleSource.Steam => TitleId.Steam(4_100_000_100),
            _ => null,
        };
        var section = new SavesSection(new FakeSaveExporter { Result = result }, new RecordingLog());

        await section.ExportCommand.ExecuteAsync(title);

        Assert.Equal(
            said,
            section.Message.EndsWith(
                "Saves that were there when you added the game are not exported. You can share them from the Files page.",
                StringComparison.Ordinal));
        using (EnglishTexts.Chinese())
        {
            await section.ExportCommand.ExecuteAsync(title);
            Assert.Equal(
                said,
                section.Message.EndsWith("添加游戏时就在里面的存档不会导出，可以在“文件”页里自己共享出来。", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(TitleSource.Local, "cancelled")]
    [InlineData(TitleSource.Local, "failed")]
    public async Task AfterAFailedOrACancelledExportNothingIsSaidOfOldSaves(TitleSource source, string how)
    {
        var exporter = new FakeSaveExporter
        {
            Holds = how == "cancelled",
            Failure = how == "failed" ? new IOException("private") : null,
        };
        var section = new SavesSection(exporter, new RecordingLog());

        var running = section.ExportCommand.ExecuteAsync(source == TitleSource.Local ? TitleId.Local("orchard") : null);
        section.ExportCancelCommand.Execute(null);
        await running;

        Assert.DoesNotContain("when you added the game", section.Message, StringComparison.Ordinal);
    }

    // A title with Windows files of its own can have a user folder to export and nothing in its own folder.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task WindowsFilesAloneDoNotReadAsTheSavesOfTheGame(bool titleFolder, bool forOne)
    {
        var export = new ExportedSaves("steam-4100000100", "steam-4100000100-1", 3, 1500) { IsTitleFolder = titleFolder };
        var section = new SavesSection(
            new FakeSaveExporter { Result = new SaveExportResult([export], 0) }, new RecordingLog());
        var title = forOne ? TitleId.Steam(4_100_000_100) : null;
        var nothingNew = forOne && !titleFolder;

        await section.ExportCommand.ExecuteAsync(title);
        Assert.Equal(
            $"Exported 1 folder: 3 files, 1.5 KB. {Where}"
                + (nothingNew ? " Paneport found nothing new in this game's folder." : string.Empty),
            section.Message);

        using (EnglishTexts.Chinese())
        {
            await section.ExportCommand.ExecuteAsync(title);
            Assert.Equal(
                "导出了 1 个文件夹，共 3 个文件，1.5 KB。打开“文件”应用，在 Paneport 的 Saves 文件夹里查看。"
                    + (nothingNew ? "这个游戏的文件夹里没有找到新的文件。" : string.Empty),
                section.Message);
        }
    }

    [Theory]
    [InlineData(false, 1, 1, false, false)]
    [InlineData(false, 2, 0, true, true)]
    [InlineData(false, 0, 2, true, false)]
    [InlineData(false, 2, 2, false, true)]
    [InlineData(true, 1, 2, true, false)]
    [InlineData(true, 2, 1, false, true)]
    public async Task WhatCouldNotBeToldApartAndWhatStayedIsSaid(
        bool hasFolder, int games, int large, bool forOne, bool canBeShared)
    {
        string[] names = ["Orchard", "Tin Kettle Workshop"];
        var result = new SaveExportResult(
            hasFolder ? [new ExportedSaves("Orchard", "Orchard-1", 3, 1500) { IsTitleFolder = true }] : [], 0)
        {
            UnknownTitles = names[..games],
            UnknownCanBeShared = canBeShared,
            LargeFilesLeft = large,
        };
        var title = forOne ? TitleId.Local("tin-kettle") : null;
        var section = new SavesSection(new FakeSaveExporter { Result = result }, new RecordingLog());
        string[] english =
        [
            hasFolder ? $"Exported 1 folder: 3 files, 1.5 KB. {Where}" : string.Empty,
            games == 0 ? string.Empty
            : $"Not everything was copied from the folder of these games: {string.Join(", ", names[..games])}. Paneport could "
                + "not tell their saves from the other files."
                + (canBeShared ? " You can share them from the Files page." : string.Empty),
            large == 0 ? string.Empty
            : large == 1 ? "1 large file of a game may have changed and was not copied."
            : "2 large files of games may have changed and were not copied.",

            // The one title is an added one, and it was told apart.
            forOne && games == 0
                ? "Saves that were there when you added the game are not exported. You can share them from the Files page."
                : string.Empty,
        ];
        string[] chinese =
        [
            hasFolder ? "导出了 1 个文件夹，共 3 个文件，1.5 KB。打开“文件”应用，在 Paneport 的 Saves 文件夹里查看。" : string.Empty,
            games == 0 ? string.Empty
            : $"这些游戏的文件夹没有全部拷贝：{string.Join('、', names[..games])}。Paneport 分不清里面哪些是存档"
                + (canBeShared ? "，可以在“文件”页里自己共享出来。" : "。"),
            large == 0 ? string.Empty : $"有 {large} 个游戏大文件可能改过，没有拷贝。",
            forOne && games == 0 ? "添加游戏时就在里面的存档不会导出，可以在“文件”页里自己共享出来。" : string.Empty,
        ];

        await section.ExportCommand.ExecuteAsync(title);
        Assert.Equal(string.Join(' ', english.Where(part => part.Length > 0)), section.Message);

        using (EnglishTexts.Chinese())
        {
            await section.ExportCommand.ExecuteAsync(title);
            Assert.Equal(string.Concat(chinese), section.Message);
        }
    }

    // The sentence stands after what else was left out, and says nothing of the game's own folder.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task WhatOfTheRegistryCouldNotBeReadIsSaid(bool hasFolder, bool forOne)
    {
        var export = new ExportedSaves("local-lantern", "local-lantern-1", 3, 1500);
        var result = new SaveExportResult(hasFolder ? [export] : [], 0) { RegistryEntriesLeft = 2 };
        var section = new SavesSection(new FakeSaveExporter { Result = result }, new RecordingLog());
        var title = forOne ? TitleId.Steam(4_100_000_100) : null;

        await section.ExportCommand.ExecuteAsync(title);
        Assert.Equal(
            string.Join(
                ' ',
                new[]
                {
                    hasFolder ? $"Exported 1 folder: 3 files, 1.5 KB. {Where}" : forOne ? "There is nothing to export." : null,
                    "Some registry entries could not be read and were not copied.",
                    forOne ? "Paneport found nothing new in this game's folder." : null,
                }.OfType<string>()),
            section.Message);

        using (EnglishTexts.Chinese())
        {
            await section.ExportCommand.ExecuteAsync(title);
            Assert.Equal(
                (hasFolder ? "导出了 1 个文件夹，共 3 个文件，1.5 KB。打开“文件”应用，在 Paneport 的 Saves 文件夹里查看。"
                    : forOne ? "没有可以导出的。" : string.Empty)
                + "注册表里有些内容读不出来，没有拷贝。"
                + (forOne ? "这个游戏的文件夹里没有找到新的文件。" : string.Empty),
                section.Message);
        }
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
    public async Task ForgetEmptiesTheResult()
    {
        var section = new SavesSection(new FakeSaveExporter(), new RecordingLog());
        await section.ExportCommand.ExecuteAsync(null);
        Assert.StartsWith("Exported 1 folder", section.Message, StringComparison.Ordinal);

        section.Forget();

        Assert.Equal((string.Empty, string.Empty), (section.Message, section.SettingsMessage));
    }

    // The list of files was made before the game was played, so the result says what it may lack.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task AnExportDuringWhichAGameRanSaysSo(int calls)
    {
        const string Said = "A game was running during the export, so its newest saves may be missing.";
        var exporter = new FakeSaveExporter { Holds = true };
        var section = new SavesSection(exporter, new RecordingLog());
        var running = section.ExportCommand.ExecuteAsync(null);

        for (var call = 0; call < calls; call++)
        {
            section.Forget();
            Assert.Equal("Copying the saves.", section.Message);
        }

        exporter.Release();
        await running;
        Assert.StartsWith("Exported 1 folder", section.Message, StringComparison.Ordinal);
        Assert.EndsWith(Said, section.Message, StringComparison.Ordinal);

        // The next export, during which nobody plays, says nothing of it.
        await section.ExportCommand.ExecuteAsync(null);
        Assert.StartsWith("Exported 1 folder", section.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Said, section.Message, StringComparison.Ordinal);
    }

    // It may have come while the game was on the screen, and nothing that was played makes it untrue.
    [Fact]
    public async Task AFailureIsNotForgotten()
    {
        var failure = new SaveExportException("There is not enough free space to export the saves.");
        var exporter = new FakeSaveExporter { Holds = true, Failure = failure };
        var section = new SavesSection(exporter, new RecordingLog());
        var running = section.ExportCommand.ExecuteAsync(null);
        section.Forget();
        exporter.Release();
        await running;
        Assert.Equal(failure.Message, section.Message);

        section.Forget();
        Assert.Equal(failure.Message, section.Message);

        exporter.Failure = null;
        await section.ExportCommand.ExecuteAsync(null);
        section.Forget();
        Assert.Equal(string.Empty, section.Message);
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
