// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Nodes;
using Paneport.Core.Compat;
using Paneport.Core.Heat;
using Paneport.Core.Settings;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The page of the defaults (<c>docs/design/native-pages.md</c> section 23).</summary>
public sealed class DefaultsPageTests : IDisposable
{
    // Members that no row of the page sets, which every change has to keep.
    private const string Others = """
        {"schemaVersion":1,"runtimes":["vcredist-v14-x64"],"translator":{"Multiblock":"0"},
        "touchLayout":"standard","play":{"controls":"controller"}}
        """;

    private const string Nothing = """{"schemaVersion":1}""";

    private readonly TemporaryFolder _folder = new();
    private readonly RecordingLog _log = new();
    private readonly FakeSettingsStore _settings = new();
    private readonly FileUserDefaultsStore _store;

    public DefaultsPageTests() => _store = new(_folder.Path, new PhysicalFileSystem(), _log, _settings);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string FilePath => Path.Combine(_folder.Path, FileUserDefaultsStore.FileName);

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task TheGroupsStandInTheirOrderWithTheirRows()
    {
        var page = await OpenAsync();

        Assert.Equal("Defaults", page.Header);
        Assert.Equal(["Picture", "Controls and language", "Advanced"], page.Groups.Select(group => group.Header));
        Assert.Equal(
            ["Resolution", "Frame rate limit", "Frame rate when hot", "Upscaling", "Aspect ratio"],
            page.Groups[0].Rows.Select(row => row.Name));
        Assert.Equal(["Touches on the game", "Program language"], page.Groups[1].Rows.Select(row => row.Name));
        Assert.Equal(["How programs run", "Translation memory", "Windows files"], page.Groups[2].Rows.Select(row => row.Name));
        Assert.Equal(DefaultsTexts.HeatExplained, page.Groups[0].Footer);
        Assert.Equal(string.Empty, page.Groups[1].Footer);
        Assert.Equal(2, page.Groups[2].Footer.Split("\n\n").Length);
    }

    [Theory]
    [InlineData("Resolution", "Automatic", "Automatic")]
    [InlineData("Frame rate limit", "Automatic", "Automatic")]
    [InlineData("Frame rate when hot", "Balanced", "Balanced")]
    [InlineData("Upscaling", "Automatic", "Automatic")]
    [InlineData("Aspect ratio", "Automatic", "Automatic")]
    [InlineData("Touches on the game", "Automatic", "Automatic")]
    [InlineData("Program language", "Automatic", "Automatic")]
    [InlineData("How programs run", "Safe", "Safe")]
    [InlineData("Translation memory", "Automatic", "Automatic")]
    [InlineData("Windows files", "Shared", "Shared")]
    public async Task ARowThatIsNotSetShowsAndTicksTheAppsOwn(string name, string value, string ticked)
    {
        var row = Row(await OpenAsync(), name);

        Assert.Equal((value, true, SettingMark.None), (row.Value, row.CanChange, row.Mark));
        Assert.Equal(ticked, Assert.Single(Entries(row), item => item.IsChecked).Text);
    }

    [Theory]
    [InlineData("Resolution", "100%")]
    [InlineData("Frame rate limit", "No limit")]
    [InlineData("Upscaling", "Plain")]
    [InlineData("Aspect ratio", "Fill the screen")]
    [InlineData("Touches on the game", "Direct")]
    [InlineData("Program language", "English (United States)")]
    public async Task TheEntryAutomaticSaysWhatTheAppTakes(string name, string appsOwn)
    {
        var first = Row(await OpenAsync(), name).Menu[0];

        var entry = Assert.Single(first);
        Assert.Equal(
            ("Automatic", $"The recommended one for tested games, \"{appsOwn}\" for the others"),
            (entry.Text, entry.Detail));
    }

    [Theory]
    [InlineData("Resolution", "60%", "Automatic", """{"graphics":{"renderScale":0.6}}""")]
    [InlineData("Frame rate limit", "40", "Automatic", """{"graphics":{"frameRateCap":40}}""")]
    [InlineData("Upscaling", "Sharper", "Automatic", """{"graphics":{"metalFx":"spatial"}}""")]
    [InlineData("Aspect ratio", "4:3", "Automatic", """{"graphics":{"aspectRatio":"4:3"}}""")]
    [InlineData("Touches on the game", "Trackpad", "Automatic", """{"play":{"touch":"trackpad"}}""")]
    [InlineData("Program language", "Japanese (Japan)", "Automatic", """{"play":{"locale":"ja-JP"}}""")]
    [InlineData("How programs run", "Faster", "Safe", """{"translator":{"TSOEnabled":"0"}}""")]
    [InlineData("Translation memory", "512 MB", "Automatic", """{"jitPoolMiB":512}""")]
    [InlineData("Windows files", "Its own", "Shared", """{"prefix":"isolated"}""")]
    public async Task ARowSetsOneMemberAndTakesItAwayAgain(string name, string choice, string takeAway, string member)
    {
        foreach (var start in (string[])[Nothing, Others])
        {
            await File.WriteAllTextAsync(FilePath, start, Token);
            var page = await OpenAsync();

            await ChooseAsync(page, name, choice);

            AssertFile(With(start, member));
            var row = Row(page, name);
            Assert.Equal(choice, row.Value);
            Assert.Equal(choice, Assert.Single(Entries(row), item => item.IsChecked).Text);

            // Absent from the file, and not stored as the app's own value.
            await ChooseAsync(page, name, takeAway);

            AssertFile(start);
            Assert.Equal(takeAway, Row(page, name).Value);
        }
    }

    [Theory]
    [InlineData("Resolution", "100%", """{"graphics":{"renderScale":1}}""")]
    [InlineData("Frame rate limit", "No limit", """{"graphics":{"frameRateCap":120}}""")]
    [InlineData("Frame rate when hot", "Balanced", """{"graphics":{"heatPreset":"balanced"}}""")]
    [InlineData("Upscaling", "Plain", """{"graphics":{"metalFx":"off"}}""")]
    [InlineData("Aspect ratio", "Fill the screen", """{"graphics":{"aspectRatio":"screen"}}""")]
    [InlineData("Touches on the game", "Direct", """{"play":{"touch":"direct"}}""")]
    [InlineData("Program language", "English (United States)", """{"play":{"locale":"en-US"}}""")]
    public async Task AChoiceThatEqualsTheAppsOwnIsStored(string name, string choice, string member)
    {
        await File.WriteAllTextAsync(FilePath, Others, Token);
        var page = await OpenAsync();

        await ChooseAsync(page, name, choice);

        AssertFile(With(Others, member));
        Assert.Equal(choice, Row(page, name).Value);
        Assert.Equal(choice, Assert.Single(Entries(Row(page, name)), item => item.IsChecked).Text);
    }

    // A file can say "Safe" itself, and can hold values that no entry offers.
    [Theory]
    [InlineData("How programs run", """{"translator":{"TSOEnabled":"1"}}""", "Safe")]
    [InlineData("Resolution", """{"graphics":{"renderScale":0.55}}""", "55%")]
    [InlineData("Translation memory", """{"jitPoolMiB":300}""", "300 MB")]
    [InlineData("Frame rate limit", """{"graphics":{"frameRateCap":50}}""", "50 frames per second (does not fit this screen, not used)")]
    [InlineData("Frame rate limit", """{"graphics":{"frameRateCap":144}}""", "No limit")]
    public async Task AValueOfTheFileIsShownAndTicked(string name, string member, string value)
    {
        await File.WriteAllTextAsync(FilePath, With(Nothing, member), Token);

        var row = Row(await OpenAsync(), name);

        Assert.Equal(value, row.Value);
        Assert.Equal(value, Assert.Single(Entries(row), item => item.IsChecked).Text);
    }

    [Fact]
    public async Task TheFrameRatesGoByTheScreen()
    {
        Assert.Equal(
            ["Automatic", "No limit", "60", "40", "30", "24"],
            Entries(Row(await OpenAsync(), "Frame rate limit")).Select(item => item.Text));
        Assert.Equal(
            ["Automatic", "No limit", "30"],
            Entries(Row(await OpenAsync(60), "Frame rate limit")).Select(item => item.Text));

        // Without a refresh rate there is nothing to store for "No limit".
        Assert.Equal(["Automatic"], Entries(Row(await OpenAsync(0), "Frame rate limit")).Select(item => item.Text));
    }

    [Fact]
    public async Task ALimitInForceIsSaidUnderThePictureAndTheHeatRowStays()
    {
        var page = await OpenAsync();

        await ChooseAsync(page, "Frame rate limit", "40");

        Assert.Equal($"{DefaultsTexts.HeatExplained} {TitlePageTexts.RateIsFixed(40)}", page.Groups[0].Footer);
        Assert.True(Row(page, "Frame rate when hot").CanChange);
        await ChooseAsync(page, "Frame rate limit", "No limit");
        Assert.Equal(DefaultsTexts.HeatExplained, page.Groups[0].Footer);
    }

    [Fact]
    public async Task CustomHasTwoSteppersThatGiveWayToEachOther()
    {
        var page = await OpenAsync();
        Assert.Equal(5, page.Groups[0].Rows.Count);

        await ChooseAsync(page, "Frame rate when hot", "Custom");

        Assert.Equal(
            ["Resolution", "Frame rate limit", "Frame rate when hot", "When cool", "When hot", "Upscaling", "Aspect ratio"],
            page.Groups[0].Rows.Select(row => row.Name));
        var cool = SettingsPageTests.Row<StepperRowViewModel>(page, "When cool");
        var hot = SettingsPageTests.Row<StepperRowViewModel>(page, "When hot");
        Assert.Equal((24, 120, "80 fps", "40 fps"), (cool.Minimum, cool.Maximum, cool.Value, hot.Value));

        cool.Change(30);
        await page.Saved;
        Assert.Equal(("30 fps", "30 fps"), (cool.Value, hot.Value));
        Assert.Equal(new HeatPoints(30, 30), _settings.Saved!.CustomHeatPoints);

        hot.Change(50);
        await page.Saved;
        Assert.Equal(("50 fps", "50 fps"), (cool.Value, hot.Value));
        Assert.Equal(new HeatPoints(50, 50), _settings.Saved!.CustomHeatPoints);

        await ChooseAsync(page, "Frame rate when hot", "Power saving");
        Assert.Equal(5, page.Groups[0].Rows.Count);
    }

    [Fact]
    public async Task TwoQuickChangesAreBothSaved()
    {
        var store = new FakeUserDefaultsStore();
        var page = await OpenAsync(store: store);
        var gate = store.SaveGate = new TaskCompletionSource();

        Choose(page, "Resolution", "60%");
        Choose(page, "Upscaling", "Sharper");
        gate.SetResult();
        await page.Saved;

        Assert.Equal(new GraphicsSettings { RenderScale = 0.6, MetalFx = MetalFxMode.Spatial }, store.Saved.Graphics);
        Assert.Equal(("60%", "Sharper"), (Row(page, "Resolution").Value, Row(page, "Upscaling").Value));
    }

    // A second tap on a stepper comes before the first one is written.
    [Fact]
    public async Task TwoQuickStepsAreBothCounted()
    {
        var store = new FakeUserDefaultsStore { Saved = new() { Graphics = new() { HeatPreset = HeatPreset.Custom } } };
        var page = await OpenAsync(store: store);
        var gate = _settings.SaveGate = new TaskCompletionSource();
        var cool = SettingsPageTests.Row<StepperRowViewModel>(page, "When cool");
        var hot = SettingsPageTests.Row<StepperRowViewModel>(page, "When hot");

        cool.Change(cool.Number - 1);
        Assert.Equal(79, cool.Number);
        cool.Change(cool.Number - 1);
        hot.Change(hot.Number + 1);
        gate.SetResult();
        await page.Saved;

        Assert.Equal(new HeatPoints(78, 41), _settings.Saved!.CustomHeatPoints);
        Assert.Equal((78, 41), (cool.Number, hot.Number));
    }

    [Fact]
    public async Task AFailedSaveSaysSoAndShowsWhatIsStored()
    {
        var store = new FakeUserDefaultsStore { Saved = new() { Graphics = new() { HeatPreset = HeatPreset.Custom } } };
        var page = await OpenAsync(store: store);
        store.SaveFailure = new IOException("/private/made-up");
        _settings.SaveFailure = new IOException("/private/made-up");

        await ChooseAsync(page, "Program language", "Japanese (Japan)");

        Assert.Equal("The settings could not be saved.", page.Groups[0].Footer);
        Assert.Equal("Automatic", Row(page, "Program language").Value);
        var cool = SettingsPageTests.Row<StepperRowViewModel>(page, "When cool");
        cool.Change(100);
        await page.Saved;
        Assert.Equal(80, cool.Number);
        Assert.DoesNotContain(_log.Lines, line => line.Message.Contains("made-up", StringComparison.Ordinal));

        store.SaveFailure = null;
        await ChooseAsync(page, "Program language", "Japanese (Japan)");
        Assert.Equal(DefaultsTexts.HeatExplained, page.Groups[0].Footer);
    }

    [Fact]
    public async Task ShownAgainItReadsAfreshAndNeverBesideASave()
    {
        var store = new FakeUserDefaultsStore();
        var page = await OpenAsync(store: store);
        page.NotifyShown();
        store.Saved = new() { Prefix = PrefixMode.Isolated };

        page.NotifyHidden();
        page.NotifyShown();
        await page.Reload;
        Assert.Equal("Its own", Row(page, "Windows files").Value);

        var gate = store.SaveGate = new TaskCompletionSource();
        Choose(page, "Resolution", "60%");
        page.NotifyHidden();
        page.NotifyShown();
        Assert.False(page.Reload.IsCompleted);
        gate.SetResult();
        await page.Reload;

        Assert.Equal("60%", Row(page, "Resolution").Value);
    }

    [Fact]
    public async Task NothingCanBeChangedUntilTheDefaultsAreRead()
    {
        var store = new FakeUserDefaultsStore();
        var gate = store.LoadGate = new TaskCompletionSource();
        var page = new DefaultsPageViewModel(store, _settings, 120, null, _log);
        page.NotifyShown();
        var loading = page.LoadAsync(Token);
        var row = Row(page, "Resolution");
        Assert.Equal((string.Empty, false, 0), (row.Value, row.CanChange, row.Menu.Count));

        gate.SetResult();
        await loading;

        Assert.Equal(("Automatic", true, 2), (row.Value, row.CanChange, row.Menu.Count));
    }

    [Fact]
    public async Task TheRowsAreChineseForAChinesePlayer()
    {
        using var chinese = EnglishTexts.Chinese();

        var page = await OpenAsync();

        Assert.Equal("默认设定", page.Header);
        Assert.Equal(["运行方式", "翻译内存", "系统环境"], page.Groups[2].Rows.Select(row => row.Name));
        Assert.Equal("自动", Row(page, "分辨率").Value);
        Assert.Equal("测过的游戏用推荐的，其他是“100%”", Row(page, "分辨率").Menu[0][0].Detail);
    }

    private static SettingRowViewModel Row(DefaultsPageViewModel page, string name) =>
        SettingsPageTests.Row<SettingRowViewModel>(page, name);

    private static IEnumerable<ShelfMenuItem> Entries(SettingRowViewModel row) => row.Menu.SelectMany(section => section);

    private static void Choose(DefaultsPageViewModel page, string name, string text) =>
        Entries(Row(page, name)).Single(item => item.Text == text).Command.Execute(null);

    private static Task ChooseAsync(DefaultsPageViewModel page, string name, string text)
    {
        Choose(page, name, text);
        return page.Saved;
    }

    // The members of the second file added to those of the first; objects are merged one level deep.
    private static string With(string start, string member)
    {
        var result = JsonNode.Parse(start)!.AsObject();
        foreach (var (name, value) in JsonNode.Parse(member)!.AsObject())
        {
            if (value is JsonObject added && result[name] is JsonObject there)
            {
                foreach (var (key, part) in added)
                {
                    there[key] = part!.DeepClone();
                }
            }
            else
            {
                result[name] = value!.DeepClone();
            }
        }

        return result.ToJsonString();
    }

    private void AssertFile(string expected)
    {
        var written = File.ReadAllText(FilePath);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(written)), written);
    }

    private async Task<DefaultsPageViewModel> OpenAsync(int refreshRate = 120, IUserDefaultsStore? store = null)
    {
        var page = new DefaultsPageViewModel(store ?? _store, _settings, refreshRate, null, _log);
        await page.LoadAsync(Token);
        return page;
    }
}
