// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Heat;
using Paneport.Core.Input;
using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.Settings;
using Paneport.Core.Steam;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests;

public sealed class SettingsViewModelTests
{
    [Fact]
    public async Task ShowsTheSavedLocaleWithoutSavingIt()
    {
        var fakes = new FakeServices();
        fakes.UserDefaults.Saved = German;

        var settings = await LoadAsync(fakes);

        Assert.Equal("Settings", settings.Header);
        Assert.Equal("de-DE", settings.SelectedLocale?.Tag);
        Assert.Equal(0, fakes.UserDefaults.SaveCount);
    }

    [Fact]
    public async Task ChangingTheLocaleSavesIt()
    {
        var fakes = new FakeServices();
        var settings = await LoadAsync(fakes);

        settings.SelectedLocale = LocaleOption.Find("fr-FR");
        await (settings.SaveCommand.ExecutionTask ?? Task.CompletedTask);

        Assert.Equal("fr-FR", fakes.UserDefaults.Saved.Play?.Locale);
        Assert.Equal((1, 0), (fakes.UserDefaults.SaveCount, fakes.Settings.SaveCount));
    }

    // A value that nobody touched must give way to a reviewed one, so it is not written.
    [Fact]
    public async Task OnlyWhatTheUserChoseIsSaved()
    {
        var fakes = new FakeServices();
        var settings = await LoadAsync(fakes);

        settings.SelectedTouchMode = TouchModeOption.Find(TouchMouseMode.Off);
        await (settings.SaveCommand.ExecutionTask ?? Task.CompletedTask);

        Assert.Equal(new UserDefaults { Play = new() { Touch = TouchMouseMode.Off } }, fakes.UserDefaults.Saved);
    }

    // S0.3.5: a setting round-trips through the store, as when the user leaves the page and
    // comes back to a new one.
    [Fact]
    public async Task ALocaleRoundTripsThroughTheStore()
    {
        var fakes = new FakeServices();
        var first = await LoadAsync(fakes);
        first.SelectedLocale = LocaleOption.Find("ja-JP");
        await (first.SaveCommand.ExecutionTask ?? Task.CompletedTask);

        var second = await LoadAsync(fakes);

        Assert.Equal("ja-JP", second.SelectedLocale?.Tag);
    }

    [Fact]
    public async Task ChoosingTheShownLocaleAgainDoesNotSave()
    {
        var fakes = new FakeServices();
        var settings = await LoadAsync(fakes);

        settings.SelectedLocale = LocaleOption.Find(AppSettings.Default.Locale);

        Assert.Equal(0, fakes.UserDefaults.SaveCount);
    }

    [Fact]
    public async Task AFailedSaveIsLoggedWithoutItsMessage()
    {
        var fakes = new FakeServices();
        fakes.UserDefaults.SaveFailure = new IOException("detail that must stay out of the log");
        var settings = await LoadAsync(fakes);

        settings.SelectedLocale = LocaleOption.Find("pl-PL");
        await (settings.SaveCommand.ExecutionTask ?? Task.CompletedTask);

        var error = Assert.Single(fakes.Log.Lines, line => line.Level == LogLevel.Error);
        Assert.Contains(nameof(IOException), error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("detail", error.Message, StringComparison.Ordinal);
    }

    // The page says so when a save fails, and the next save that works clears it.
    [Fact]
    public async Task AFailedSaveIsShownUntilASaveWorks()
    {
        var fakes = new FakeServices();
        fakes.UserDefaults.SaveFailure = new IOException("detail that must stay off the page");
        var settings = await LoadAsync(fakes);
        Assert.Null(settings.SaveError);

        settings.SelectedLocale = LocaleOption.Find("pl-PL");
        await (settings.SaveCommand.ExecutionTask ?? Task.CompletedTask);
        Assert.Equal("The settings could not be saved.", settings.SaveError);

        fakes.UserDefaults.SaveFailure = null;
        settings.SelectedLocale = LocaleOption.Find("it-IT");
        await (settings.SaveCommand.ExecutionTask ?? Task.CompletedTask);
        Assert.Null(settings.SaveError);
        Assert.Equal("it-IT", fakes.UserDefaults.Saved.Play?.Locale);
    }

    // While the page loads, what it shows is not yet the saved value, so a choice then would be
    // overwritten by the load. The view keeps the choice disabled; the view model ignores it too.
    [Fact]
    public async Task AChoiceWhileThePageLoadsIsNotSaved()
    {
        var fakes = new FakeServices();
        fakes.UserDefaults.Saved = German;
        fakes.Settings.LoadGate = new TaskCompletionSource();
        var settings = fakes.ToSettingsViewModel(new FakeNavigator());

        var loading = settings.LoadAsync(TestContext.Current.CancellationToken);
        settings.SelectedLocale = LocaleOption.Find("fr-FR");
        fakes.Settings.LoadGate.SetResult();
        await loading;

        Assert.Equal(0, fakes.UserDefaults.SaveCount);
        Assert.Equal("de-DE", fakes.UserDefaults.Saved.Play?.Locale);
        Assert.Equal("de-DE", settings.SelectedLocale?.Tag);
    }

    // A newer change cancels the save before it, which is no failure.
    [Fact]
    public async Task ASaveThatANewerChangeSupersedesIsNoError()
    {
        var fakes = new FakeServices();
        var settings = await LoadAsync(fakes);
        fakes.UserDefaults.SaveGate = new TaskCompletionSource();

        settings.SelectedLocale = LocaleOption.Find("fr-FR");
        var firstSave = settings.SaveCommand.ExecutionTask ?? Task.CompletedTask;
        settings.SelectedLocale = LocaleOption.Find("it-IT");
        var secondSave = settings.SaveCommand.ExecutionTask ?? Task.CompletedTask;
        fakes.UserDefaults.SaveGate.SetResult();
        await firstSave;
        await secondSave;

        Assert.Equal("it-IT", fakes.UserDefaults.Saved.Play?.Locale);
        Assert.Equal(1, fakes.UserDefaults.SaveCount);
        Assert.DoesNotContain(fakes.Log.Lines, line => line.Level == LogLevel.Error);
    }

    [Fact]
    public async Task AnUnsupportedSavedLocaleLeavesNoChoiceMarked()
    {
        var fakes = new FakeServices();
        fakes.UserDefaults.Saved = new() { Play = new() { Locale = "xx-XX" } };

        var settings = await LoadAsync(fakes);

        Assert.Null(settings.SelectedLocale);
    }

    [Theory]
    [InlineData(SteamSignInState.SignedOut, "Signed out")]
    [InlineData(SteamSignInState.SignedIn, "Signed in")]
    public void ShowsTheSteamSignInState(SteamSignInState state, string expected)
    {
        var fakes = new FakeServices();
        fakes.Steam.SignInState = state;

        var settings = fakes.ToSettingsViewModel(new FakeNavigator());

        Assert.Equal(expected, settings.SteamAccountText);
    }

    [Fact]
    public void TheJitBlockShowsTheStateAndFollowsTheFlowOnlyWhileShown()
    {
        var fakes = new FakeServices();
        fakes.Host.JitStatus = new JitStatus { State = JitState.NotDebugged };
        var settings = fakes.ToSettingsViewModel(new FakeNavigator());
        Assert.Equal("Not enabled (not_debugged)", settings.JitStateText);
        settings.NotifyShown();

        fakes.Host.JitStatus = new JitStatus { State = JitState.Ready };
        fakes.Jit.Refresh();
        Assert.Equal("Ready (ready)", settings.JitStateText);

        settings.NotifyHidden();
        fakes.Host.JitStatus = new JitStatus { State = JitState.Failed };
        fakes.Jit.Refresh();
        Assert.Equal("Ready (ready)", settings.JitStateText);

        settings.NotifyShown();
        Assert.Equal("Failed (failed)", settings.JitStateText);
    }

    [Fact]
    public void TheJitBlockSaysSoWhenTheStateCannotBeRead()
    {
        var fakes = new FakeServices();
        fakes.Host.JitUnreadable = true;

        Assert.Equal("Unknown (cannot be read)", fakes.ToSettingsViewModel(new FakeNavigator()).JitStateText);
    }

    [Fact]
    public async Task OpeningTheJitSetupPushesItsPageThroughTheNavigator()
    {
        var fakes = new FakeServices();
        var navigator = new FakeNavigator();
        var settings = fakes.ToSettingsViewModel(navigator);

        await settings.OpenJitSetupCommand.ExecuteAsync(null);

        var page = Assert.IsType<JitSetupViewModel>(Assert.Single(navigator.Pushed));
        Assert.Equal("JIT setup", page.Header);
    }

    // S6.1.5: the way touches on the game act as the mouse is saved at once, like the locale.
    [Fact]
    public async Task TheTouchModesAreThreeInPlainWordsAndDirectIsChosenByDefault()
    {
        var settings = await LoadAsync(new FakeServices());

        Assert.Equal(["Direct", "Trackpad", "Off"], settings.TouchModes.Select(option => option.Name));
        Assert.Equal("The pointer jumps to the finger", settings.TouchModes[0].Description);
        Assert.Equal("The finger moves the pointer", settings.TouchModes[1].Description);
        Assert.Equal(TouchMouseMode.Direct, settings.SelectedTouchMode?.Mode);
    }

    [Fact]
    public async Task ShowsTheSavedTouchModeWithoutSavingIt()
    {
        var fakes = new FakeServices();
        fakes.UserDefaults.Saved = new() { Play = new() { Touch = TouchMouseMode.Trackpad } };

        var settings = await LoadAsync(fakes);

        Assert.Equal(TouchMouseMode.Trackpad, settings.SelectedTouchMode?.Mode);
        Assert.Equal(0, fakes.UserDefaults.SaveCount);
    }

    [Theory]
    [InlineData(TouchMouseMode.Trackpad)]
    [InlineData(TouchMouseMode.Off)]
    public async Task ChoosingATouchModeSavesItAndKeepsTheLocale(TouchMouseMode mode)
    {
        var fakes = new FakeServices();
        fakes.UserDefaults.Saved = German;
        var settings = await LoadAsync(fakes);

        settings.SelectedTouchMode = TouchModeOption.Find(mode);
        await (settings.SaveCommand.ExecutionTask ?? Task.CompletedTask);

        Assert.Equal(mode, fakes.UserDefaults.Saved.Play?.Touch);
        Assert.Equal("de-DE", fakes.UserDefaults.Saved.Play?.Locale);
        Assert.Equal(1, fakes.UserDefaults.SaveCount);
        Assert.Equal(mode, (await LoadAsync(fakes)).SelectedTouchMode?.Mode);
    }

    [Fact]
    public async Task ChangingTheLocaleKeepsTheSavedTouchMode()
    {
        var fakes = new FakeServices();
        fakes.UserDefaults.Saved = new() { Play = new() { Locale = "de-DE", Touch = TouchMouseMode.Off } };
        var settings = await LoadAsync(fakes);

        settings.SelectedLocale = LocaleOption.Find("fr-FR");
        await (settings.SaveCommand.ExecutionTask ?? Task.CompletedTask);

        Assert.Equal(TouchMouseMode.Off, fakes.UserDefaults.Saved.Play?.Touch);
    }

    [Fact]
    public async Task ChoosingTheShownTouchModeAgainOrOneWhileLoadingDoesNotSave()
    {
        var fakes = new FakeServices();
        var settings = await LoadAsync(fakes);
        settings.SelectedTouchMode = TouchModeOption.Find(TouchMouseMode.Direct);
        Assert.Equal(0, fakes.UserDefaults.SaveCount);

        fakes.UserDefaults.Saved = new() { Play = new() { Touch = TouchMouseMode.Trackpad } };
        fakes.Settings.LoadGate = new TaskCompletionSource();
        var loading = fakes.ToSettingsViewModel(new FakeNavigator());
        var load = loading.LoadAsync(TestContext.Current.CancellationToken);
        loading.SelectedTouchMode = TouchModeOption.Find(TouchMouseMode.Off);
        fakes.Settings.LoadGate.SetResult();
        await load;

        Assert.Equal(0, fakes.UserDefaults.SaveCount);
        Assert.Equal(TouchMouseMode.Trackpad, loading.SelectedTouchMode?.Mode);
    }

    // S8.4.6: which frame rate cap applies in each thermal state.
    [Fact]
    public async Task TheHeatPresetsAreFourWithBalancedChosenByDefault()
    {
        var settings = await LoadAsync(new FakeServices());

        Assert.Equal(["Power saving", "Balanced", "Performance", "Custom"], settings.HeatPresets.Select(option => option.Name));
        Assert.Equal(HeatPreset.Balanced, settings.SelectedHeatPreset?.Preset);
        Assert.False(settings.IsCustomHeat);
        Assert.Equal((80, 40), (settings.CustomNormalRate, settings.CustomHighRate));
    }

    [Fact]
    public async Task ChoosingAHeatPresetSavesItAndCustomShowsItsNumbers()
    {
        var fakes = new FakeServices();
        var settings = await LoadAsync(fakes);

        settings.SelectedHeatPreset = HeatPresetOption.Find(HeatPreset.Custom);
        await (settings.SaveCommand.ExecutionTask ?? Task.CompletedTask);

        Assert.True(settings.IsCustomHeat);
        Assert.Equal(HeatPreset.Custom, fakes.UserDefaults.Saved.Graphics?.HeatPreset);
        Assert.Equal(HeatPreset.Custom, (await LoadAsync(fakes)).SelectedHeatPreset?.Preset);
    }

    // The hot rate is never above the cool one: the number that the user did not choose gives way.
    [Fact]
    public async Task TheCustomNumbersKeepTheirOrderAndAreSaved()
    {
        var fakes = new FakeServices();
        var settings = await LoadAsync(fakes);

        settings.CustomNormalRate = 30;
        await (settings.SaveCommand.ExecutionTask ?? Task.CompletedTask);
        Assert.Equal((30, 30), (settings.CustomNormalRate, settings.CustomHighRate));
        Assert.Equal(new HeatPoints(30, 30), fakes.Settings.Saved?.CustomHeatPoints);

        settings.CustomHighRate = 100;
        await (settings.SaveCommand.ExecutionTask ?? Task.CompletedTask);
        Assert.Equal((100, 100), (settings.CustomNormalRate, settings.CustomHighRate));
        Assert.Equal(new HeatPoints(100, 100), fakes.Settings.Saved?.CustomHeatPoints);
    }

    [Fact]
    public async Task ShowsTheSavedHeatSettingsWithoutSavingThem()
    {
        var fakes = new FakeServices();
        fakes.UserDefaults.Saved = new() { Graphics = new() { HeatPreset = HeatPreset.Saving } };
        fakes.Settings.Saved = AppSettings.Default with { CustomHeatPoints = new HeatPoints(60, 24) };

        var settings = await LoadAsync(fakes);

        Assert.Equal(HeatPreset.Saving, settings.SelectedHeatPreset?.Preset);
        Assert.Equal((60, 24), (settings.CustomNormalRate, settings.CustomHighRate));
        Assert.Equal((0, 0), (fakes.Settings.SaveCount, fakes.UserDefaults.SaveCount));
    }

    private static UserDefaults German => new() { Play = new() { Locale = "de-DE" } };

    private static async Task<SettingsViewModel> LoadAsync(FakeServices fakes)
    {
        var settings = fakes.ToSettingsViewModel(new FakeNavigator());
        await settings.LoadAsync(TestContext.Current.CancellationToken);
        return settings;
    }
}
