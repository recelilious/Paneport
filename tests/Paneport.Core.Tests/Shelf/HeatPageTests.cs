// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Heat;
using Paneport.Core.Settings;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The page of the frame rate by heat (<c>docs/design/native-pages.md</c> section 25).</summary>
public sealed class HeatPageTests
{
    private readonly RecordingLog _log = new();
    private readonly FakeSettingsStore _settings = new();
    private readonly FakeUserDefaultsStore _store = new();
    private readonly FakeNavigator _navigator = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ItShowsTheCurveOfThePresetInForce()
    {
        var page = await OpenAsync();

        Assert.Equal("Frame rate when hot", page.Header);
        var group = Assert.Single(page.Groups);
        var curve = Assert.IsType<HeatCurveRowViewModel>(Assert.Single(group.Rows));
        Assert.Equal((HeatPreset.Balanced, new HeatPoints(80, 40)), (curve.Preset, curve.Points));
        Assert.Equal((true, false), (curve.CanChange, curve.CanMove));
        Assert.Equal("At most about 80 fps when cool, and about 40 fps when hot", curve.Words);
        Assert.Equal(DefaultsTexts.HeatComesAndGoes, group.Footer);
        Assert.Equal(
            ["Power saving", "Balanced", "Performance", "Custom"],
            HeatCurveRowViewModel.Presets.Select(option => option.Name));
    }

    [Theory]
    [InlineData(HeatPreset.Saving, 60, 30)]
    [InlineData(HeatPreset.Performance, 120, 60)]
    [InlineData(HeatPreset.Custom, 90, 50)]
    public async Task AChosenPresetIsStoredBesideTheOtherDefaults(HeatPreset preset, int normal, int high)
    {
        _settings.Saved = AppSettings.Default with { CustomHeatPoints = new(90, 50) };
        _store.Saved = new() { JitPoolMiB = 512, Graphics = new() { RenderScale = 0.6 } };
        var page = await OpenAsync();
        var curve = CurveOf(page);

        curve.Choose(preset);

        // The control has moved already, so the page follows it before the file is written.
        Assert.Equal((preset, new HeatPoints(normal, high)), (curve.Preset, curve.Points));
        await page.Saved;
        Assert.Equal(
            new UserDefaults { JitPoolMiB = 512, Graphics = new() { RenderScale = 0.6, HeatPreset = preset } }, _store.Saved);

        // Balanced is stored like the others, although it is the app's own.
        curve.Choose(HeatPreset.Balanced);
        await page.Saved;
        Assert.Equal(HeatPreset.Balanced, _store.Saved.Graphics!.HeatPreset);
        Assert.Equal(0, _settings.SaveCount);
    }

    [Fact]
    public async Task CustomHasTwoSteppersThatGiveWayToEachOther()
    {
        var page = await OpenAsync();

        CurveOf(page).Choose(HeatPreset.Custom);
        await page.Saved;

        Assert.Equal(["Frame rate when hot", "When cool", "When hot"], page.Groups[0].Rows.Select(row => row.Name));
        Assert.Equal($"{DefaultsTexts.MoveThePoints} {DefaultsTexts.HeatComesAndGoes}", page.Groups[0].Footer);
        var (cool, hot) = (Stepper(page, "When cool"), Stepper(page, "When hot"));
        Assert.Equal((24, 120, "80 fps", "40 fps"), (cool.Minimum, cool.Maximum, cool.Value, hot.Value));

        cool.Change(30);
        await page.Saved;
        Assert.Equal(("30 fps", "30 fps"), (cool.Value, hot.Value));
        Assert.Equal(new HeatPoints(30, 30), _settings.Saved!.CustomHeatPoints);

        hot.Change(50);
        await page.Saved;
        Assert.Equal(("50 fps", "50 fps"), (cool.Value, hot.Value));
        Assert.Equal((new HeatPoints(50, 50), new HeatPoints(50, 50)), (_settings.Saved!.CustomHeatPoints, CurveOf(page).Points));

        CurveOf(page).Choose(HeatPreset.Saving);
        await page.Saved;
        Assert.Single(page.Groups[0].Rows);
        Assert.Equal(new HeatPoints(60, 30), CurveOf(page).Points);
    }

    // A second tap on a stepper comes before the first one is written.
    [Fact]
    public async Task TwoQuickStepsAreBothCounted()
    {
        var page = await OpenCustomAsync();
        var gate = _settings.SaveGate = new TaskCompletionSource();
        var (cool, hot) = (Stepper(page, "When cool"), Stepper(page, "When hot"));

        cool.Change(cool.Number - 1);
        Assert.Equal(79, cool.Number);
        cool.Change(cool.Number - 1);
        hot.Change(hot.Number + 1);
        gate.SetResult();
        await page.Saved;

        Assert.Equal(new HeatPoints(78, 41), _settings.Saved!.CustomHeatPoints);
        Assert.Equal((78, 41), (cool.Number, hot.Number));
    }

    // What is read back after a save is older than a step that came in the meantime.
    [Fact]
    public async Task AStepWhileTheOneBeforeIsReadBackStays()
    {
        var page = await OpenCustomAsync();
        var gate = _settings.SaveGate = new TaskCompletionSource();
        var cool = Stepper(page, "When cool");
        List<int> shown = [];
        cool.PropertyChanged += (_, change) => shown.AddRange(change.PropertyName == nameof(cool.Number) ? [cool.Number] : []);
        cool.Change(79);
        _settings.Loaded = () =>
        {
            _settings.Loaded = null;
            cool.Change(78);
        };

        gate.SetResult();
        await page.Saved;
        await page.Saved;

        Assert.Equal([79, 78], shown);
        Assert.Equal(new HeatPoints(78, 40), _settings.Saved!.CustomHeatPoints);
    }

    [Fact]
    public async Task AFingerMovesThePointsAndTheyAreSavedOnceItLeaves()
    {
        var page = await OpenCustomAsync();
        var curve = CurveOf(page);

        curve.Move(new HeatPoints(100, 40));
        curve.Move(new HeatPoints(35, 35));

        Assert.Equal(new HeatPoints(35, 35), curve.Points);
        Assert.Equal((35, 35), (Stepper(page, "When cool").Number, Stepper(page, "When hot").Number));
        Assert.Equal(0, _settings.SaveCount);

        curve.EndMove();
        await page.Saved;
        Assert.Equal((1, new HeatPoints(35, 35)), (_settings.SaveCount, _settings.Saved!.CustomHeatPoints));

        // One that comes back to where it was has nothing to save, and neither has a mere touch.
        curve.Move(new HeatPoints(70, 35));
        curve.Move(new HeatPoints(35, 35));
        curve.EndMove();
        curve.EndMove();
        await page.Saved;
        Assert.Equal((1, new HeatPoints(35, 35)), (_settings.SaveCount, curve.Points));
    }

    // The save of a step ends while a finger moves a point already.
    [Fact]
    public async Task ASaveThatEndsMeanwhileLeavesThePointsToTheFinger()
    {
        var page = await OpenCustomAsync();
        var curve = CurveOf(page);
        var gate = _settings.SaveGate = new TaskCompletionSource();
        Stepper(page, "When hot").Change(41);

        curve.Move(new HeatPoints(100, 41));
        gate.SetResult();
        await page.Saved;

        Assert.Equal(new HeatPoints(100, 41), curve.Points);
        curve.EndMove();
        await page.Saved;
        Assert.Equal(new HeatPoints(100, 41), _settings.Saved!.CustomHeatPoints);
    }

    [Fact]
    public async Task APageThatIsLeftSavesWhereTheFingerWas()
    {
        var page = await OpenCustomAsync();
        CurveOf(page).Move(new HeatPoints(100, 40));

        page.NotifyHidden();
        await page.Saved;

        Assert.Equal(new HeatPoints(100, 40), _settings.Saved!.CustomHeatPoints);
    }

    [Fact]
    public async Task OnlyCustomCanBeMoved()
    {
        var page = await OpenAsync();
        var curve = CurveOf(page);

        curve.Move(new HeatPoints(100, 40));
        curve.EndMove();
        await page.Saved;

        Assert.Equal((HeatPoints.Default, 0), (curve.Points, _settings.SaveCount));
    }

    [Fact]
    public async Task AFailedSaveSaysSoAndShowsWhatIsStored()
    {
        var page = await OpenCustomAsync();
        var curve = CurveOf(page);
        _store.SaveFailure = _settings.SaveFailure = new IOException("/private/made-up");

        curve.Choose(HeatPreset.Saving);
        await page.Saved;
        Assert.Equal(("The settings could not be saved.", HeatPreset.Custom), (page.Groups[0].Footer, curve.Preset));

        curve.Move(new HeatPoints(100, 40));
        curve.EndMove();
        await page.Saved;
        Assert.Equal((HeatPoints.Default, 80), (curve.Points, Stepper(page, "When cool").Number));
        Assert.DoesNotContain(_log.Lines, line => line.Message.Contains("made-up", StringComparison.Ordinal));

        _store.SaveFailure = null;
        curve.Choose(HeatPreset.Saving);
        await page.Saved;
        Assert.Equal(DefaultsTexts.HeatComesAndGoes, page.Groups[0].Footer);
    }

    // A limit that no session applies holds nothing: one above the screen's rate, and one that does not divide it.
    [Theory]
    [InlineData(40, true)]
    [InlineData(120, false)]
    [InlineData(50, false)]
    public async Task ALimitOfTheDefaultsIsSaid(int cap, bool said)
    {
        _store.Saved = new() { Graphics = new() { FrameRateCap = cap } };

        var footer = (await OpenAsync()).Groups[0].Footer;

        Assert.Equal(said ? $"{DefaultsTexts.HeatComesAndGoes} {TitlePageTexts.RateIsFixed(cap)}" : DefaultsTexts.HeatComesAndGoes, footer);
    }

    // The two pages share what is read and saved, so the row is right also while a save still runs.
    [Fact]
    public async Task BackOnTheDefaultsTheRowNamesThePreset()
    {
        var defaults = await OpenDefaultsAsync();
        var page = await OpenFromAsync(defaults);
        var row = SettingsPageTests.Plain(defaults, "Frame rate when hot");
        Assert.Equal((RowKind.Page, "Balanced"), (row.Kind, row.Value));
        var gate = _store.SaveGate = new TaskCompletionSource();

        CurveOf(page).Choose(HeatPreset.Performance);
        page.NotifyHidden();
        defaults.NotifyShown();

        Assert.Equal("Performance", row.Value);
        gate.SetResult();
        await defaults.Reload;
        Assert.Equal(("Performance", HeatPreset.Performance), (row.Value, _store.Saved.Graphics!.HeatPreset));

        // A page that is gone follows nothing any more.
        SettingsPageTests.Row<SettingRowViewModel>(defaults, "Frame rate limit").Menu[1][^1].Command.Execute(null);
        await defaults.Saved;
        Assert.Equal(DefaultsTexts.HeatComesAndGoes, page.Groups[0].Footer);
    }

    [Fact]
    public async Task NothingCanBeChangedUntilTheDefaultsAreRead()
    {
        var gate = _store.LoadGate = new TaskCompletionSource();
        var defaults = new DefaultsPageViewModel(_store, _settings, 120, null, _navigator, _log);
        SettingsPageTests.Plain(await ShownAsync(defaults), "Frame rate when hot").Command!.Execute(null);
        var page = Assert.IsType<HeatPageViewModel>(_navigator.Pushed[^1]);
        page.NotifyShown();
        var curve = CurveOf(page);

        curve.Choose(HeatPreset.Saving);
        Assert.Equal((false, HeatPreset.Balanced), (curve.CanChange, curve.Preset));

        gate.SetResult();
        await UntilReadAsync(curve);
        curve.Choose(HeatPreset.Saving);
        await page.Saved;
        Assert.Equal(HeatPreset.Saving, _store.Saved.Graphics!.HeatPreset);
    }

    [Fact]
    public async Task TheTextsAreChineseForAChinesePlayer()
    {
        using var chinese = EnglishTexts.Chinese();

        var page = await OpenCustomAsync();

        Assert.Equal("发热时的帧率", page.Header);
        Assert.Equal("不热时最多约 80 帧，发烫时最多约 40 帧", CurveOf(page).Words);
        Assert.Equal(
            "上下拖动两个点，或者点图下面的加减号。手机变热时马上降，凉下来一分钟后再升回去。", page.Groups[0].Footer);
    }

    private static HeatCurveRowViewModel CurveOf(HeatPageViewModel page) =>
        Assert.IsType<HeatCurveRowViewModel>(page.Groups[0].Rows[0]);

    private static StepperRowViewModel Stepper(HeatPageViewModel page, string name) =>
        SettingsPageTests.Row<StepperRowViewModel>(page, name);

    private static Task<DefaultsPageViewModel> ShownAsync(DefaultsPageViewModel page)
    {
        page.NotifyShown();
        return Task.FromResult(page);
    }

    // The gate lets the reading go on, which ends on the test's own context.
    private static async Task UntilReadAsync(HeatCurveRowViewModel curve)
    {
        for (var waited = 0; !curve.CanChange; waited++)
        {
            Assert.True(waited < 1000, "The defaults were not read.");
            await Task.Delay(10, Token);
        }
    }

    private Task<HeatPageViewModel> OpenCustomAsync()
    {
        _store.Saved = new() { Graphics = new() { HeatPreset = HeatPreset.Custom } };
        return OpenAsync();
    }

    private async Task<HeatPageViewModel> OpenAsync() => await OpenFromAsync(await OpenDefaultsAsync());

    private async Task<DefaultsPageViewModel> OpenDefaultsAsync()
    {
        var page = await ShownAsync(new(_store, _settings, 120, null, _navigator, _log));
        await page.LoadAsync(Token);
        return page;
    }

    // As the stack of the pages does it: the page below is hidden, and the new one is shown and loaded.
    private async Task<HeatPageViewModel> OpenFromAsync(DefaultsPageViewModel defaults)
    {
        defaults.NotifyHidden();
        var row = SettingsPageTests.Plain(defaults, TitlePageTexts.FrameRateWhenHot);
        await ((IAsyncRelayCommand)row.Command!).ExecuteAsync(null);
        var page = Assert.IsType<HeatPageViewModel>(_navigator.Pushed[^1]);
        page.NotifyShown();
        return page;
    }
}
