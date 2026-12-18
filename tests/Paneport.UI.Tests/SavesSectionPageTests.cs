// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Paneport.Core.Saves;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// S7.0.2 on a phone-sized window: the Game saves section of Settings, with its notice that the saves
// are not backed up and its export button, over a fake exporter.
public sealed class SavesSectionPageTests
{
    [AvaloniaFact]
    public void TheNoticeIsShownAndWithoutAnExporterThereIsNoExportButton()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var harness = SteamPageKit.Show(new FakeServices());
        harness.OpenSection(ShellSection.Settings);
        var page = harness.Page<SettingsPage>();

        var texts = ShellHarness.TextsIn(page);

        Assert.Contains("Game saves", texts);
        Assert.Contains(
            texts,
            static text => text.Contains("not backed up", StringComparison.Ordinal) && text.Contains("lose this device", StringComparison.Ordinal));
        Assert.False(SteamPageKit.IsShown(page, "ExportSaves"));
        Assert.False(SteamPageKit.IsShown(page, "SavesExportText"));
        Assert.False(SteamPageKit.IsShown(page, "SavesMessage"));
        Assert.False(SteamPageKit.IsShown(page, "SavesProgress"));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void TheExportButtonRunsTheExportAndShowsWhatItMade()
    {
        using var warnings = AvaloniaWarnings.Record();
        var exporter = new FakeSaveExporter();
        using var harness = SteamPageKit.Show(new FakeServices { SaveExporter = exporter });
        harness.OpenSection(ShellSection.Settings);
        var page = harness.Page<SettingsPage>();

        var button = SteamPageKit.Button(page, "ExportSaves");
        Assert.Contains(
            ShellHarness.TextsIn(page),
            static text => text.Contains("Saves folder of Paneport in the Files app", StringComparison.Ordinal));
        Assert.True(button.Bounds.Height >= 44);
        Assert.False(SteamPageKit.IsShown(page, "SavesMessage"));

        SteamPageKit.Tap(harness, button);

        Assert.Equal(1, exporter.Calls);
        Assert.Contains(
            "Exported 1 folder: 3 files, 1.5 KB. Open the Files app and look in Paneport, in the Saves folder.",
            ShellHarness.TextsIn(page));
        Assert.False(SteamPageKit.IsShown(page, "SavesProgress"));
        Assert.False(SteamPageKit.IsShown(page, "CancelExport"));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void WhileTheExportRunsTheProgressAndCancelAreShownAndCancelStopsIt()
    {
        using var warnings = AvaloniaWarnings.Record();
        var exporter = new FakeSaveExporter { Holds = true };
        using var harness = SteamPageKit.Show(new FakeServices { SaveExporter = exporter });
        harness.OpenSection(ShellSection.Settings);
        var page = harness.Page<SettingsPage>();

        SteamPageKit.Tap(harness, SteamPageKit.Button(page, "ExportSaves"));

        Assert.True(SteamPageKit.IsShown(page, "SavesProgress"));
        Assert.True(SteamPageKit.IsShown(page, "CancelExport"));
        Assert.False(SteamPageKit.Button(page, "ExportSaves").IsEffectivelyEnabled);
        Assert.Contains("Copying the saves.", ShellHarness.TextsIn(page));

        SteamPageKit.Tap(harness, SteamPageKit.Button(page, "CancelExport"));
        harness.Settle();

        Assert.False(SteamPageKit.IsShown(page, "SavesProgress"));
        Assert.True(SteamPageKit.Button(page, "ExportSaves").IsEffectivelyEnabled);
        Assert.Contains("The export was cancelled. Nothing was added to the Saves folder.", ShellHarness.TextsIn(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void AFailureIsShownInPlaceOfTheResult()
    {
        using var warnings = AvaloniaWarnings.Record();
        var exporter = new FakeSaveExporter { Failure = new SaveExportException("There is not enough free space to export the saves.") };
        using var harness = SteamPageKit.Show(new FakeServices { SaveExporter = exporter });
        harness.OpenSection(ShellSection.Settings);
        var page = harness.Page<SettingsPage>();

        SteamPageKit.Tap(harness, SteamPageKit.Button(page, "ExportSaves"));

        Assert.Contains("There is not enough free space to export the saves.", ShellHarness.TextsIn(page));
        Assert.True(SteamPageKit.Button(page, "ExportSaves").IsEffectivelyEnabled);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void AResultWithNoExportsSaysThatThereIsNothingToExport()
    {
        using var warnings = AvaloniaWarnings.Record();
        var exporter = new FakeSaveExporter { Result = new SaveExportResult([], 0) };
        using var harness = SteamPageKit.Show(new FakeServices { SaveExporter = exporter });
        harness.OpenSection(ShellSection.Settings);
        var page = harness.Page<SettingsPage>();

        SteamPageKit.Tap(harness, SteamPageKit.Button(page, "ExportSaves"));

        Assert.Equal(1, exporter.Calls);
        Assert.Contains("There are no game saves to export yet.", ShellHarness.TextsIn(page));
        Assert.True(SteamPageKit.Button(page, "ExportSaves").IsEffectivelyEnabled);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task ASecondTapWhileTheExportRunsStartsNothingAndTheButtonWorksAgainAfterwards()
    {
        using var warnings = AvaloniaWarnings.Record();
        var exporter = new FakeSaveExporter { Holds = true };
        using var harness = SteamPageKit.Show(new FakeServices { SaveExporter = exporter });
        harness.OpenSection(ShellSection.Settings);
        var page = harness.Page<SettingsPage>();
        var button = SteamPageKit.Button(page, "ExportSaves");

        SteamPageKit.Tap(harness, button);
        Assert.False(button.IsEffectivelyEnabled);
        SteamPageKit.Tap(harness, button);

        Assert.Equal(1, exporter.Calls);

        // The export ends on a worker thread and its result comes back to the UI thread, so the test
        // waits for the command and does not guess at a time.
        var saves = Assert.IsType<SettingsViewModel>(page.DataContext).Saves;
        exporter.Release();
        await (saves.ExportCommand.ExecutionTask ?? throw new InvalidOperationException("The export did not start."));
        harness.Settle();

        Assert.Contains(
            "Exported 1 folder: 3 files, 1.5 KB. Open the Files app and look in Paneport, in the Saves folder.",
            ShellHarness.TextsIn(page));
        Assert.True(button.IsEffectivelyEnabled);

        // A held export has been released, so the next one finishes at once.
        SteamPageKit.Tap(harness, button);
        Assert.Equal(2, exporter.Calls);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaTheory]
    [InlineData(1, "1 link was not copied.")]
    [InlineData(2, "2 links were not copied.")]
    public void ALinkThatWasLeftOutIsCountedInTheResult(int skipped, string expected)
    {
        using var warnings = AvaloniaWarnings.Record();
        var exporter = new FakeSaveExporter
        {
            Result = new SaveExportResult([new ExportedSaves("shared", "shared-20261115T120000Z", 3, 1500)], skipped),
        };
        using var harness = SteamPageKit.Show(new FakeServices { SaveExporter = exporter });
        harness.OpenSection(ShellSection.Settings);
        var page = harness.Page<SettingsPage>();

        SteamPageKit.Tap(harness, SteamPageKit.Button(page, "ExportSaves"));

        Assert.Contains(ShellHarness.TextsIn(page), text => text.Contains(expected, StringComparison.Ordinal));
        Assert.Empty(warnings.Entries);
    }
}
