// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Heat;
using Paneport.Core.Input;
using Paneport.Core.Logging;
using Paneport.Core.Settings;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Settings;

// S1.3.5: the settings file over a fake file system. Settings round-trip, an interrupted write
// leaves the previous file, an unreadable file falls back to the defaults with a log line, and
// the store runs its saves and loads in order (app-shell.md section 10).
public sealed class FileSettingsStoreTests
{
    private const string Folder = "/container/Library/Application Support/Paneport/settings";
    private const string FilePath = Folder + "/settings.json";
    private const string TemporaryPath = FilePath + ".tmp";

    private static AppSettings German => new() { Locale = "de-DE" };

    private static AppSettings Japanese => new() { Locale = "ja-JP" };

    [Fact]
    public async Task SettingsRoundTripThroughTheFile()
    {
        var files = new FakeFileSystem();
        using var store = new FileSettingsStore(Folder, files, new RecordingLog());

        await store.SaveAsync(German, TestContext.Current.CancellationToken);

        Assert.Equal(German, await store.LoadAsync(TestContext.Current.CancellationToken));
        Assert.Equal([FilePath], files.Replacements);
        Assert.Null(files.Content(TemporaryPath));
    }

    [Fact]
    public async Task TheFileIsJsonWithItsVersion()
    {
        var files = new FakeFileSystem();
        using var store = new FileSettingsStore(Folder, files, new RecordingLog());

        await store.SaveAsync(German, TestContext.Current.CancellationToken);

        Assert.Equal("{\n  \"version\": 1,\n  \"locale\": \"de-DE\",\n  \"touchMouseMode\": \"direct\",\n  \"heatPreset\": \"balanced\",\n  \"heatNormalRate\": 80,\n  \"heatHighRate\": 40,\n  \"shelfView\": \"list\",\n  \"shelfSource\": \"all\",\n  \"shelfShowsTools\": false,\n  \"downloadsOnWifiOnly\": true,\n  \"developerMode\": false,\n  \"preparationWorked\": false,\n  \"touchMouseExplained\": false,\n  \"keyboardAtTheTop\": false,\n  \"keyboardOpacity\": 85,\n  \"prefixesNoted\": false\n}", Encoding.UTF8.GetString(files.Content(FilePath)!));
    }

    [Theory]
    [InlineData(TouchMouseMode.Direct, "direct")]
    [InlineData(TouchMouseMode.Trackpad, "trackpad")]
    [InlineData(TouchMouseMode.Off, "off")]
    public async Task TheTouchMouseModeRoundTripsAsAName(TouchMouseMode mode, string name)
    {
        var files = new FakeFileSystem();
        using var store = new FileSettingsStore(Folder, files, new RecordingLog());
        var settings = German with { TouchMouseMode = mode };

        await store.SaveAsync(settings, TestContext.Current.CancellationToken);

        Assert.Contains($"\"touchMouseMode\": \"{name}\"", Encoding.UTF8.GetString(files.Content(FilePath)!));
        Assert.Equal(settings, await store.LoadAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void TheTouchMouseModeIsDirectUntilTheUserChangesIt() =>
        Assert.Equal(TouchMouseMode.Direct, AppSettings.Default.TouchMouseMode);

    [Theory]
    [InlineData("{\"version\": 1, \"locale\": \"de-DE\"}")]
    [InlineData("{\"version\": 1, \"locale\": \"de-DE\", \"touchMouseMode\": \"a newer mode\"}")]
    [InlineData("{\"version\": 1, \"locale\": \"de-DE\", \"touchMouseMode\": \"\"}")]
    [InlineData("{\"version\": 1, \"locale\": \"de-DE\", \"touchMouseMode\": null}")]
    [InlineData("{\"version\": 1, \"locale\": \"de-DE\", \"touchMouseMode\": \"Trackpad\"}")]
    [InlineData("{\"version\": 1, \"locale\": \"de-DE\", \"touchMouseMode\": 2}")]
    [InlineData("{\"version\": 1, \"locale\": \"de-DE\", \"touchMouseMode\": {\"a\": [1]}}")]
    public async Task AMissingOrUnknownTouchMouseModeGivesTheDefaultAndKeepsTheFile(string content)
    {
        var files = new FakeFileSystem();
        files.SetContent(FilePath, Encoding.UTF8.GetBytes(content));
        var log = new RecordingLog();
        using var store = new FileSettingsStore(Folder, files, log);

        Assert.Equal(German, await store.LoadAsync(TestContext.Current.CancellationToken));
        Assert.Empty(log.Lines);
    }

    [Theory]
    [InlineData(HeatPreset.Saving, "saving")]
    [InlineData(HeatPreset.Balanced, "balanced")]
    [InlineData(HeatPreset.Performance, "performance")]
    [InlineData(HeatPreset.Custom, "custom")]
    public async Task TheHeatPresetAndItsPointsRoundTrip(HeatPreset preset, string name)
    {
        var files = new FakeFileSystem();
        using var store = new FileSettingsStore(Folder, files, new RecordingLog());
        var settings = German with { HeatPreset = preset, CustomHeatPoints = new HeatPoints(110, 24) };

        await store.SaveAsync(settings, TestContext.Current.CancellationToken);

        Assert.Contains($"\"heatPreset\": \"{name}\"", Encoding.UTF8.GetString(files.Content(FilePath)!));
        Assert.Equal(settings, await store.LoadAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void TheHeatPresetIsBalancedAndCustomStartsAsItUntilTheUserChangesThem()
    {
        Assert.Equal(HeatPreset.Balanced, AppSettings.Default.HeatPreset);
        Assert.Equal(new HeatPoints(80, 40), AppSettings.Default.CustomHeatPoints);
        _ = Assert.Throws<ArgumentException>(() => AppSettings.Default with { CustomHeatPoints = new HeatPoints(40, 80) });
    }

    [Theory]
    [InlineData("")]
    [InlineData(", \"heatPreset\": \"a newer preset\", \"heatNormalRate\": 121, \"heatHighRate\": 40")]
    [InlineData(", \"heatPreset\": 3, \"heatNormalRate\": 40, \"heatHighRate\": 41")]
    [InlineData(", \"heatNormalRate\": 80, \"heatHighRate\": 23")]
    [InlineData(", \"heatNormalRate\": 90")]
    [InlineData(", \"heatNormalRate\": \"90\", \"heatHighRate\": 40.5")]
    public async Task AMissingUnknownOrOutOfRangeHeatSettingGivesTheDefaultAndKeepsTheFile(string members)
    {
        var files = new FakeFileSystem();
        files.SetContent(FilePath, Encoding.UTF8.GetBytes("{\"version\": 1, \"locale\": \"de-DE\"" + members + "}"));
        var log = new RecordingLog();
        using var store = new FileSettingsStore(Folder, files, log);

        Assert.Equal(German, await store.LoadAsync(TestContext.Current.CancellationToken));
        Assert.Empty(log.Lines);
    }

    [Theory]
    [InlineData(ShelfView.List, ShelfSource.All, false, "list", "all")]
    [InlineData(ShelfView.Covers, ShelfSource.Steam, true, "covers", "steam")]
    [InlineData(ShelfView.Covers, ShelfSource.Files, true, "covers", "files")]
    public async Task TheShelfsChoicesRoundTripAsNames(ShelfView view, ShelfSource source, bool tools, string viewName, string sourceName)
    {
        var files = new FakeFileSystem();
        using var store = new FileSettingsStore(Folder, files, new RecordingLog());
        var settings = German with { ShelfView = view, ShelfSource = source, ShelfShowsTools = tools };

        await store.SaveAsync(settings, TestContext.Current.CancellationToken);

        var text = Encoding.UTF8.GetString(files.Content(FilePath)!);
        Assert.Contains($"\"shelfView\": \"{viewName}\"", text);
        Assert.Contains($"\"shelfSource\": \"{sourceName}\"", text);
        Assert.Equal(settings, await store.LoadAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("")]
    [InlineData(", \"shelfView\": \"a newer view\", \"shelfSource\": 3, \"shelfShowsTools\": \"true\"")]
    [InlineData(", \"shelfView\": null, \"shelfSource\": {\"a\": [1]}, \"shelfShowsTools\": 1")]
    public async Task AMissingOrUnknownShelfChoiceGivesTheDefaultAndKeepsTheFile(string members)
    {
        var files = new FakeFileSystem();
        files.SetContent(FilePath, Encoding.UTF8.GetBytes("{\"version\": 1, \"locale\": \"de-DE\"" + members + "}"));
        var log = new RecordingLog();
        using var store = new FileSettingsStore(Folder, files, log);

        Assert.Equal(German, await store.LoadAsync(TestContext.Current.CancellationToken));
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task ThatDownloadsMayUseCellularDataRoundTrips()
    {
        var files = new FakeFileSystem();
        using var store = new FileSettingsStore(Folder, files, new RecordingLog());
        var settings = German with { DownloadsOnWifiOnly = false };

        await store.SaveAsync(settings, TestContext.Current.CancellationToken);

        Assert.Contains("\"downloadsOnWifiOnly\": false", Encoding.UTF8.GetString(files.Content(FilePath)!));
        Assert.Equal(settings, await store.LoadAsync(TestContext.Current.CancellationToken));
    }

    // A file from before the switch has no word of it.
    [Theory]
    [InlineData("")]
    [InlineData(", \"downloadsOnWifiOnly\": \"false\"")]
    [InlineData(", \"downloadsOnWifiOnly\": null")]
    public async Task DownloadsKeepToWifiUntilThePlayerTurnsThatOff(string members)
    {
        var files = new FakeFileSystem();
        files.SetContent(FilePath, Encoding.UTF8.GetBytes("{\"version\": 1, \"locale\": \"de-DE\"" + members + "}"));
        var log = new RecordingLog();
        using var store = new FileSettingsStore(Folder, files, log);

        var settings = await store.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(German, settings);
        Assert.True(settings.DownloadsOnWifiOnly);
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task TheDeveloperModeRoundTrips()
    {
        var files = new FakeFileSystem();
        using var store = new FileSettingsStore(Folder, files, new RecordingLog());
        var settings = German with { DeveloperMode = true };

        await store.SaveAsync(settings, TestContext.Current.CancellationToken);

        Assert.Contains("\"developerMode\": true", Encoding.UTF8.GetString(files.Content(FilePath)!));
        Assert.Equal(settings, await store.LoadAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("")]
    [InlineData(", \"developerMode\": \"true\"")]
    [InlineData(", \"developerMode\": null")]
    public async Task AMissingOrUnknownDeveloperModeIsOffAndKeepsTheFile(string members)
    {
        var files = new FakeFileSystem();
        files.SetContent(FilePath, Encoding.UTF8.GetBytes("{\"version\": 1, \"locale\": \"de-DE\"" + members + "}"));
        var log = new RecordingLog();
        using var store = new FileSettingsStore(Folder, files, log);

        Assert.Equal(German, await store.LoadAsync(TestContext.Current.CancellationToken));
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task ThatTheTouchMouseWasExplainedRoundTrips()
    {
        var files = new FakeFileSystem();
        using var store = new FileSettingsStore(Folder, files, new RecordingLog());
        var settings = German with { TouchMouseExplained = true };

        await store.SaveAsync(settings, TestContext.Current.CancellationToken);

        Assert.Contains("\"touchMouseExplained\": true", Encoding.UTF8.GetString(files.Content(FilePath)!));
        Assert.Equal(settings, await store.LoadAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(20, 20)]
    [InlineData(100, 100)]
    [InlineData(19, 85)]
    [InlineData(101, 85)]
    public async Task TheKeyboardsPlaceAndStrengthRoundTripAndAStrengthOutOfRangeGivesTheDefault(int saved, int read)
    {
        var files = new FakeFileSystem();
        using var store = new FileSettingsStore(Folder, files, new RecordingLog());

        await store.SaveAsync(
            German with { KeyboardAtTheTop = true, KeyboardOpacity = saved }, TestContext.Current.CancellationToken);
        var loaded = await store.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Contains("\"keyboardAtTheTop\": true", Encoding.UTF8.GetString(files.Content(FilePath)!));
        Assert.Equal((true, read), (loaded.KeyboardAtTheTop, loaded.KeyboardOpacity));
    }

    [Fact]
    public async Task ThatThePreparationWorkedRoundTrips()
    {
        var files = new FakeFileSystem();
        using var store = new FileSettingsStore(Folder, files, new RecordingLog());
        var settings = German with { PreparationWorked = true };

        await store.SaveAsync(settings, TestContext.Current.CancellationToken);

        Assert.Contains("\"preparationWorked\": true", Encoding.UTF8.GetString(files.Content(FilePath)!));
        Assert.Equal(settings, await store.LoadAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ThatThePrefixesAreNotedRoundTrips()
    {
        var files = new FakeFileSystem();
        using var store = new FileSettingsStore(Folder, files, new RecordingLog());
        var settings = German with { PrefixesNoted = true };

        await store.SaveAsync(settings, TestContext.Current.CancellationToken);

        Assert.Contains("\"prefixesNoted\": true", Encoding.UTF8.GetString(files.Content(FilePath)!));
        Assert.Equal(settings, await store.LoadAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("")]
    [InlineData(", \"preparationWorked\": \"true\", \"prefixesNoted\": \"true\"")]
    [InlineData(", \"preparationWorked\": null, \"prefixesNoted\": null")]
    public async Task AMissingOrUnknownMarkIsNotSetAndKeepsTheFile(string members)
    {
        var files = new FakeFileSystem();
        files.SetContent(FilePath, Encoding.UTF8.GetBytes("{\"version\": 1, \"locale\": \"de-DE\"" + members + "}"));
        var log = new RecordingLog();
        using var store = new FileSettingsStore(Folder, files, log);

        Assert.Equal(German, await store.LoadAsync(TestContext.Current.CancellationToken));
        Assert.Empty(log.Lines);
    }

    [Theory]
    [InlineData(FirstStartProgress.Begun, "begun")]
    [InlineData(FirstStartProgress.Done, "done")]
    public async Task HowFarTheFirstStartIsRoundTripsAsAName(FirstStartProgress progress, string name)
    {
        var files = new FakeFileSystem();
        using var store = new FileSettingsStore(Folder, files, new RecordingLog());
        var settings = German with { FirstStart = progress };

        await store.SaveAsync(settings, TestContext.Current.CancellationToken);

        Assert.Contains($"\"firstStart\": \"{name}\"", Encoding.UTF8.GetString(files.Content(FilePath)!));
        Assert.Equal(settings, await store.LoadAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("")]
    [InlineData(", \"firstStart\": \"a newer state\"")]
    [InlineData(", \"firstStart\": null")]
    [InlineData(", \"firstStart\": true")]
    public async Task AMissingOrUnknownFirstStartIsNotBegunAndKeepsTheFile(string members)
    {
        var files = new FakeFileSystem();
        files.SetContent(FilePath, Encoding.UTF8.GetBytes("{\"version\": 1, \"locale\": \"de-DE\"" + members + "}"));
        var log = new RecordingLog();
        using var store = new FileSettingsStore(Folder, files, log);

        Assert.Equal(German, await store.LoadAsync(TestContext.Current.CancellationToken));
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task AnUpdateChangesWhatIsSavedWithNothingInBetween()
    {
        var files = new FakeFileSystem();
        using var store = new FileSettingsStore(Folder, files, new RecordingLog());
        await store.SaveAsync(German, TestContext.Current.CancellationToken);
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        files.HoldWrites = hold;

        var first = store.UpdateAsync(saved => saved with { ShelfView = ShelfView.Covers }, TestContext.Current.CancellationToken);
        var second = store.UpdateAsync(saved => saved with { Locale = "ja-JP" }, TestContext.Current.CancellationToken);
        hold.SetResult();
        await first;
        await second;

        Assert.Equal(Japanese with { ShelfView = ShelfView.Covers }, await store.LoadAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AnUpdateThatCannotReadTheFileFailsAndKeepsIt()
    {
        var files = new FakeFileSystem();
        using var store = new FileSettingsStore(Folder, files, new RecordingLog());
        await store.SaveAsync(German, TestContext.Current.CancellationToken);
        files.FailReads = true;

        await Assert.ThrowsAsync<IOException>(
            () => store.UpdateAsync(saved => saved with { ShelfView = ShelfView.Covers }, TestContext.Current.CancellationToken));

        files.FailReads = false;
        Assert.Equal(German, await store.LoadAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task NoFileGivesTheDefaultsWithoutALogLine()
    {
        var log = new RecordingLog();
        using var store = new FileSettingsStore(Folder, new FakeFileSystem(), log);

        Assert.Equal(AppSettings.Default, await store.LoadAsync(TestContext.Current.CancellationToken));
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task AnInterruptedWriteLeavesThePreviousFile()
    {
        var files = new FakeFileSystem();
        var log = new RecordingLog();
        using var store = new FileSettingsStore(Folder, files, log);
        await store.SaveAsync(German, TestContext.Current.CancellationToken);
        var previous = files.Content(FilePath);

        files.FailNextWrite = true;
        await Assert.ThrowsAsync<IOException>(() => store.SaveAsync(Japanese, TestContext.Current.CancellationToken));

        Assert.Equal(previous, files.Content(FilePath));
        Assert.Null(files.Content(TemporaryPath));
        Assert.Equal(German, await store.LoadAsync(TestContext.Current.CancellationToken));
        Assert.Empty(log.Lines);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("{\"version\": 2, \"locale\": \"de-DE\"}")]
    [InlineData("{\"version\": 1}")]
    [InlineData("{\"version\": 1, \"locale\": \"  \"}")]
    [InlineData("[]")]
    public async Task AnUnreadableFileFallsBackToTheDefaultsWithALogLine(string content)
    {
        var files = new FakeFileSystem();
        files.SetContent(FilePath, Encoding.UTF8.GetBytes(content));
        var log = new RecordingLog();
        using var store = new FileSettingsStore(Folder, files, log);

        Assert.Equal(AppSettings.Default, await store.LoadAsync(TestContext.Current.CancellationToken));

        var line = Assert.Single(log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Equal("The settings file could not be read; the defaults apply.", line.Message);
    }

    [Fact]
    public async Task AFileThatCannotBeOpenedFallsBackToTheDefaultsWithItsTypeLogged()
    {
        var files = new FakeFileSystem();
        files.SetContent(FilePath, Encoding.UTF8.GetBytes("{\"version\": 1, \"locale\": \"de-DE\"}"));
        files.FailReads = true;
        var log = new RecordingLog();
        using var store = new FileSettingsStore(Folder, files, log);

        Assert.Equal(AppSettings.Default, await store.LoadAsync(TestContext.Current.CancellationToken));
        Assert.Equal("Reading the settings file failed with IOException; the defaults apply.", Assert.Single(log.Lines).Message);
    }

    [Fact]
    public async Task ASaveCancelledBeforeItsFileIsReplacedLeavesThePreviousFile()
    {
        var files = new FakeFileSystem();
        using var store = new FileSettingsStore(Folder, files, new RecordingLog());
        await store.SaveAsync(German, TestContext.Current.CancellationToken);

        using var newer = new CancellationTokenSource();
        files.HoldWrites = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var save = store.SaveAsync(Japanese, newer.Token);
        await newer.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => save);
        files.HoldWrites = null;
        Assert.Equal(German, await store.LoadAsync(TestContext.Current.CancellationToken));
        Assert.Single(files.Replacements);
    }

    [Fact]
    public async Task ALoadWaitsForAPendingSave()
    {
        var files = new FakeFileSystem();
        using var store = new FileSettingsStore(Folder, files, new RecordingLog());
        await store.SaveAsync(German, TestContext.Current.CancellationToken);

        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        files.HoldWrites = hold;
        var save = store.SaveAsync(Japanese, TestContext.Current.CancellationToken);
        var load = store.LoadAsync(TestContext.Current.CancellationToken);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(load.IsCompleted);

        hold.SetResult();
        await save;
        Assert.Equal(Japanese, await load);
    }
}
