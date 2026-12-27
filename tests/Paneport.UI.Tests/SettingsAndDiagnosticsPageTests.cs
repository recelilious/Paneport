// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Paneport.Core.Heat;
using Paneport.Core.Input;
using Paneport.Core.Settings;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

public sealed class SettingsAndDiagnosticsPageTests
{
    [AvaloniaFact]
    public void SettingsShowsTheLocaleAndTheSteamState()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var harness = ShellHarness.Show();

        harness.OpenSection(ShellSection.Settings);

        var page = harness.Page<SettingsPage>();
        var locale = page.FindControl<ComboBox>("LocaleChoice");
        Assert.NotNull(locale);
        Assert.Equal(AppSettings.Default.Locale, Assert.IsType<LocaleOption>(locale.SelectedItem).Tag);
        Assert.Equal("Signed out", page.FindControl<TextBlock>("SteamAccount")?.Text);
        Assert.Equal("Settings", harness.View.FindControl<TextBlock>("Heading")?.Text);
        Assert.Empty(warnings.Entries);
    }

    // S6.1.5: the three ways of treating touches on the game are listed in plain words, and a
    // choice is saved at once.
    [AvaloniaFact]
    public void SettingsOffersTheThreeTouchModesAndSavesTheChoice()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var harness = ShellHarness.Show();
        harness.OpenSection(ShellSection.Settings);
        var choice = harness.Page<SettingsPage>().FindControl<ListBox>("TouchModeChoice");
        Assert.NotNull(choice);
        Assert.True(choice.IsEnabled);
        Assert.Equal(TouchMouseMode.Direct, Assert.IsType<TouchModeOption>(choice.SelectedItem).Mode);
        var texts = ShellHarness.TextsIn(choice);
        Assert.Contains("The pointer jumps to the finger", texts);
        Assert.Contains("The finger moves the pointer", texts);
        Assert.Contains("Off", texts);

        choice.SelectedItem = TouchModeOption.Find(TouchMouseMode.Trackpad);
        harness.Settle();

        Assert.Equal(TouchMouseMode.Trackpad, harness.Fakes.UserDefaults.Saved.Play?.Touch);
        harness.OpenSection(ShellSection.Diagnostics);
        harness.OpenSection(ShellSection.Settings);
        var again = harness.Page<SettingsPage>().FindControl<ListBox>("TouchModeChoice");
        Assert.Equal(TouchMouseMode.Trackpad, Assert.IsType<TouchModeOption>(again?.SelectedItem).Mode);
        Assert.Empty(warnings.Entries);
    }

    // S8.4.6: the four presets are listed with what they do, the two numbers show under Custom alone, and
    // the choices are saved at once.
    [AvaloniaFact]
    public void SettingsOffersTheHeatPresetsAndCustomItsTwoNumbers()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var harness = ShellHarness.Show();
        harness.OpenSection(ShellSection.Settings);
        var page = harness.Page<SettingsPage>();
        var choice = page.FindControl<ListBox>("HeatPresetChoice");
        var custom = page.FindControl<StackPanel>("CustomHeat");
        Assert.NotNull(choice);
        Assert.NotNull(custom);
        Assert.Equal(HeatPreset.Balanced, Assert.IsType<HeatPresetOption>(choice.SelectedItem).Preset);
        Assert.Contains("80 fps when cool, 40 when hot", ShellHarness.TextsIn(choice));
        Assert.False(custom.IsVisible);

        choice.SelectedItem = HeatPresetOption.Find(HeatPreset.Custom);
        harness.Settle();
        Assert.True(custom.IsVisible);
        var normal = page.FindControl<Slider>("CustomNormalChoice");
        var high = page.FindControl<Slider>("CustomHighChoice");
        Assert.Equal(80, normal?.Value);
        Assert.Equal(40, high?.Value);

        high!.Value = 90;
        harness.Settle();

        Assert.Equal(90, normal!.Value);
        Assert.Equal("When hot: 90 fps", page.FindControl<TextBlock>("CustomHighText")?.Text);
        Assert.Equal(HeatPreset.Custom, harness.Fakes.UserDefaults.Saved.Graphics?.HeatPreset);
        Assert.Equal(new HeatPoints(90, 90), harness.Fakes.Settings.Saved?.CustomHeatPoints);
        Assert.Empty(warnings.Entries);
    }

    // The automated twin of L0 acceptance step 8: a changed setting is still shown after
    // another page was opened.
    [AvaloniaFact]
    public void AChangedLocaleIsStillShownAfterVisitingAnotherPage()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var harness = ShellHarness.Show();
        harness.OpenSection(ShellSection.Settings);

        harness.Page<SettingsPage>().FindControl<ComboBox>("LocaleChoice")!.SelectedItem = LocaleOption.Find("de-DE");
        harness.Settle();
        harness.OpenSection(ShellSection.Diagnostics);
        harness.OpenSection(ShellSection.Settings);

        var locale = harness.Page<SettingsPage>().FindControl<ComboBox>("LocaleChoice");
        Assert.Equal("de-DE", Assert.IsType<LocaleOption>(locale?.SelectedItem).Tag);
        Assert.Equal("de-DE", harness.Fakes.UserDefaults.Saved.Play?.Locale);
        Assert.Empty(warnings.Entries);
    }

    // A choice made before the saved value arrives would be overwritten by it.
    [AvaloniaFact]
    public void TheLocaleChoiceWaitsForTheSettingsToLoad()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = new FakeServices();
        fakes.UserDefaults.Saved = new() { Play = new() { Locale = "de-DE" } };
        fakes.Settings.LoadGate = new TaskCompletionSource();
        using var harness = ShellHarness.Show(fakes);

        harness.OpenSection(ShellSection.Settings);
        var locale = harness.Page<SettingsPage>().FindControl<ComboBox>("LocaleChoice");
        Assert.NotNull(locale);
        Assert.False(locale.IsEffectivelyEnabled);

        fakes.Settings.LoadGate.SetResult();
        harness.Settle();

        Assert.True(locale.IsEffectivelyEnabled);
        Assert.Equal("de-DE", Assert.IsType<LocaleOption>(locale.SelectedItem).Tag);
        Assert.Empty(warnings.Entries);
    }

    // A newer navigation cancels the load of the page it leaves. With a store that takes its time,
    // that cancellation must not reach the dispatcher, where it would end the app.
    [AvaloniaFact]
    public void OpeningAnotherSectionWhileSettingsLoadsRaisesNothing()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = new FakeServices();
        fakes.Settings.LoadGate = new TaskCompletionSource();
        using var harness = ShellHarness.Show(fakes);

        harness.OpenSection(ShellSection.Settings);
        Assert.True(harness.Shell.CurrentPage.IsLoading);
        harness.OpenSection(ShellSection.Diagnostics);

        Assert.IsType<DiagnosticsViewModel>(harness.Shell.CurrentPage);
        Assert.NotNull(harness.Page<DiagnosticsPage>());
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public void DiagnosticsShowsTheHostsValues()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var harness = ShellHarness.Show();

        harness.OpenSection(ShellSection.Diagnostics);

        var texts = ShellHarness.TextsIn(harness.Page<DiagnosticsPage>());
        Assert.Contains("Fake host for tests", texts);
        Assert.Contains("1.1", texts);
        Assert.Contains("6,144 MB", texts);
        Assert.Contains("5,120 MB", texts);
        Assert.Contains("1,024 MB", texts);
        Assert.Contains("Not reached", texts);
        Assert.Equal("Diagnostics", harness.View.FindControl<TextBlock>("Heading")?.Text);
        Assert.Empty(warnings.Entries);
    }
}
