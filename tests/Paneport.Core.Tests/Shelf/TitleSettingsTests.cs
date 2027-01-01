// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Heat;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Library;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The rows of a title's settings (<c>docs/design/native-pages.md</c> section 11).</summary>
public sealed class TitleSettingsTests : IDisposable
{
    private const uint AppId = 4_100_000_600;
    private const int Resolution = 0;
    private const int Limit = 1;
    private const int WhenHot = 2;
    private const int Upscaling = 3;
    private const int Shape = 4;
    private const int Controls = 5;
    private const int Language = 6;

    private readonly ImportWorkspace _workspace = new();
    private readonly RecordingLog _log = new();
    private readonly TitleId _id = TitleId.Steam(AppId);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _workspace.Dispose();

    [Theory]
    [InlineData(Resolution, false, false, "100%", SettingMark.None, "Use the default (100%)")]
    [InlineData(Resolution, true, false, "80%", SettingMark.Recommended, "Use the recommended one (80%)")]
    [InlineData(Resolution, true, true, "60%", SettingMark.Own, "Use the recommended one (80%)")]
    [InlineData(Limit, false, false, "No limit", SettingMark.None, "Use the default (No limit)")]
    [InlineData(Limit, true, false, "40", SettingMark.Recommended, "Use the recommended one (40)")]
    [InlineData(Limit, false, true, "60", SettingMark.Own, "Use the default (No limit)")]
    [InlineData(WhenHot, false, false, "Performance", SettingMark.None, "Use the default (Performance)")]
    [InlineData(WhenHot, false, true, "Power saving", SettingMark.Own, "Use the default (Performance)")]
    [InlineData(Upscaling, false, false, "Plain", SettingMark.None, "Use the default (Plain)")]
    [InlineData(Upscaling, true, false, "Sharper", SettingMark.Recommended, "Use the recommended one (Sharper)")]
    [InlineData(Upscaling, true, true, "Plain", SettingMark.Own, "Use the recommended one (Sharper)")]
    [InlineData(Shape, false, false, "Fill the screen", SettingMark.None, "Use the default (Fill the screen)")]
    [InlineData(Shape, true, false, "16:10", SettingMark.Recommended, "Use the recommended one (16:10)")]
    [InlineData(Shape, true, true, "4:3", SettingMark.Own, "Use the recommended one (16:10)")]
    public async Task ARowShowsTheValueInForceItsMarkAndTicksOneEntry(
        int row, bool recommended, bool own, string value, SettingMark mark, string first)
    {
        _workspace.UserDefaults.Saved = new() { Graphics = new() { HeatPreset = HeatPreset.Performance } };
        if (recommended)
        {
            await ReviewAsync(Only(
                row,
                new() { RenderScale = 0.8, FrameRateCap = 40, MetalFx = MetalFxMode.Spatial, AspectRatio = AspectRatio.Ratio16x10 }));
        }

        if (own)
        {
            await SetOwnAsync(Only(
                row,
                new()
                {
                    RenderScale = 0.6,
                    FrameRateCap = 60,
                    MetalFx = MetalFxMode.Off,
                    HeatPreset = HeatPreset.Saving,
                    AspectRatio = AspectRatio.Ratio4x3,
                }));
        }

        var shown = (await OpenAsync()).Rows[row];

        Assert.Equal((value, mark, true), (shown.Value, shown.Mark, shown.CanChange));
        Assert.Equal(first, Assert.Single(shown.Menu[0]).Text);
        var ticked = Assert.Single(shown.Menu.SelectMany(section => section), item => item.IsChecked);
        Assert.Equal(own ? value : first, ticked.Text);
    }

    // The value that the default gives stays the title's own, and the first entry takes it away again.
    [Theory]
    [InlineData(Resolution, 120, "100%")]
    [InlineData(Limit, 120, "No limit")]
    [InlineData(WhenHot, 120, "Balanced")]
    [InlineData(Upscaling, 120, "Plain")]
    [InlineData(Shape, 120, "Fill the screen")]
    public async Task ChoosingTheDefaultsValueMakesItTheTitlesOwn(int row, int rate, string text)
    {
        var page = await OpenAsync(rate);

        await ChooseAsync(page, page.Rows[row].Menu[1].Single(item => item.Text == text));

        var expected = Only(
            row,
            new()
            {
                RenderScale = 1,
                FrameRateCap = rate,
                MetalFx = MetalFxMode.Off,
                HeatPreset = HeatPreset.Balanced,
                AspectRatio = AspectRatio.Screen,
            });
        Assert.Equal(expected, await OwnAsync());
        Assert.Equal((text, SettingMark.Own), (page.Rows[row].Value, page.Rows[row].Mark));

        await ChooseAsync(page, page.Rows[row].Menu[0][0]);

        Assert.Null(await OwnAsync());
        Assert.Equal(SettingMark.None, page.Rows[row].Mark);
    }

    [Fact]
    public async Task WithoutARefreshRateNoLimitStoresNothing()
    {
        var page = await OpenAsync(0);

        await ChooseAsync(page, Assert.Single(page.Rows[Limit].Menu[1]));

        Assert.Null(await OwnAsync());

        // Nothing stored would bring a recommended limit back, so there the entry is not offered.
        await ReviewAsync(new() { FrameRateCap = 40 });
        Assert.Equal(
            [GraphicsTexts.FrameRateNotUsed(40)],
            (await OpenAsync(0)).Rows[Limit].Menu[1].Select(item => item.Text));
    }

    // Only a limit that the session applies takes the heat preset out of use.
    [Theory]
    [InlineData(40, "40", "Not used", false)]
    [InlineData(50, "50 frames per second (does not fit this screen, not used)", "Balanced", true)]
    [InlineData(120, "No limit", "Balanced", true)]
    public async Task ALimitInForceLeavesTheHeatPresetUnused(int cap, string limit, string whenHot, bool canChange)
    {
        await SetOwnAsync(new() { FrameRateCap = cap, HeatPreset = canChange ? null : HeatPreset.Saving });

        var page = await OpenAsync();

        Assert.Equal(limit, page.Rows[Limit].Value);
        var hot = page.Rows[WhenHot];
        Assert.Equal((whenHot, SettingMark.None, canChange), (hot.Value, hot.Mark, hot.CanChange));
        Assert.Equal(!canChange, page.Note.Contains(TitlePageTexts.RateIsFixed(cap), StringComparison.Ordinal));
    }

    // S8.4.7: the shapes other than the screen's say what they leave beside the picture.
    [Fact]
    public async Task TheShapesOfThePictureSayWhichLeaveBlackBesideIt()
    {
        var offered = (await OpenAsync()).Rows[Shape].Menu[1];

        var beside = GraphicsTexts.BlackBeside;
        Assert.Equal(
            [("Fill the screen", ""), ("16:9", beside), ("16:10", beside), ("4:3", beside)],
            offered.Select(item => (item.Text, item.Detail)));
    }

    [Fact]
    public async Task TheNoteCountsTheOwnValuesAndExplainsTheRecommendedMark()
    {
        var page = await OpenAsync();
        Assert.Equal(TitlePageTexts.AllFollow, page.Note);
        Assert.False(page.CanReset);

        // The heat preset counts while a limit leaves it unused.
        await SetOwnAsync(new() { FrameRateCap = 40, HeatPreset = HeatPreset.Saving });
        await ReviewAsync(new() { RenderScale = 0.8 });
        page = await OpenAsync();
        Assert.Equal(
            $"{TitlePageTexts.SomeAreOwn(2)} {TitlePageTexts.RecommendedExplained} {TitlePageTexts.RateIsFixed(40)}",
            page.Note);

        await SetOwnAsync(new()
        {
            RenderScale = 1,
            FrameRateCap = 120,
            MetalFx = MetalFxMode.Off,
            HeatPreset = HeatPreset.Saving,
            AspectRatio = AspectRatio.Screen,
        });
        page = await OpenAsync();
        Assert.Equal(TitlePageTexts.SomeAreOwn(5), page.Note);
    }

    [Fact]
    public async Task TheRowsStandInTheirOrder() => Assert.Equal(
        [
            "Resolution", "Frame rate limit", "Frame rate when hot", "Upscaling", "Aspect ratio",
            "On-screen controls", "Program language",
        ],
        (await OpenAsync()).Rows.Select(row => row.Name));

    [Fact]
    public async Task TheResetTakesAllOwnValuesAway()
    {
        await _workspace.Device.SaveAsync(
            new TitleEntry
            {
                Id = EntryId,
                Graphics = new() { RenderScale = 0.6, HeatPreset = HeatPreset.Saving, AspectRatio = AspectRatio.Ratio16x9 },
                Play = new() { Controls = ControlsMode.TouchOnly },
            },
            Token);
        var page = await OpenAsync();
        Assert.True(page.CanReset);

        await page.ResetCommand.ExecuteAsync(null);

        Assert.Null(await OwnAsync());
        Assert.Null((await _workspace.Compat.LoadAsync(_id, Token)).Device.Entry?.Play);
        Assert.False(page.CanReset);
        Assert.All(page.Rows, row => Assert.Equal(SettingMark.None, row.Mark));
    }

    // The program and the start without Steam are no settings of the count.
    [Fact]
    public async Task TheResetLeavesTheChosenProgram()
    {
        var program = new ExecutableSpec { Path = "tools/editor.exe" };
        await _workspace.Device.SaveAsync(
            new TitleEntry
            {
                Id = EntryId,
                Executable = program,
                WithoutSteam = true,
                Graphics = new() { RenderScale = 0.6 },
            },
            Token);
        var page = await OpenAsync();

        await page.ResetCommand.ExecuteAsync(null);

        var own = (await _workspace.Compat.LoadAsync(_id, Token)).Device.Entry!;
        Assert.Equal((program, true, null), (own.Executable, own.WithoutSteam, own.Graphics));
    }

    [Fact]
    public async Task TheResetTakesTheChoiceOfControlPresetsAwayAndLeavesThePresetsFile()
    {
        var preset = new OwnPreset(ControlPresetNames.NewOwn(), _id, TitleControlPresets.Default.Gamepad.Preset);
        await _workspace.Presets.SaveAsync(preset, Token);
        await _workspace.Device.SaveAsync(
            new TitleEntry { Id = EntryId, ControlPresets = new() { Gamepad = new() { Preset = preset.Id } } }, Token);
        var page = await OpenAsync();

        // It is no setting of the count.
        Assert.Equal($"{TitlePageTexts.AllFollow} The on-screen controls are adjusted for it too.", page.Note);
        Assert.True(page.CanReset);

        await page.ResetCommand.ExecuteAsync(null);

        Assert.Null((await _workspace.Compat.LoadAsync(_id, Token)).Device.Entry?.ControlPresets);
        Assert.Equal(TitlePageTexts.AllFollow, page.Note);
        Assert.False(page.CanReset);
        Assert.Single(await _workspace.Presets.ListAsync(_id, Token));
    }

    // A read that starts beside a save must not show what the file held before it, and entries that did
    // not change keep their list.
    [Fact]
    public async Task ReadingAgainKeepsASaveThatRunsAndTheUnchangedLists()
    {
        var page = await OpenAsync();
        var unchanged = page.Rows[Upscaling].Menu;

        page.Rows[Resolution].Menu[1].Single(item => item.Text == "60%").Command.Execute(null);
        await page.LoadAsync(Token);

        Assert.Equal("60%", page.Rows[Resolution].Value);
        Assert.Same(unchanged, page.Rows[Upscaling].Menu);
    }

    [Fact]
    public async Task ASaveThatFailsLeavesTheValueAndSaysSo()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        var file = Assert.Single(Directory.GetFiles(
            _workspace.Storage.PathOf(StorageLayout.Compat), "local-*.json", SearchOption.AllDirectories));
        var page = await OpenAsync(id: id);
        Directory.CreateDirectory(file + ".tmp");
        var said = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        page.PropertyChanged += (_, e) =>
        {
            if (page.Note == "The change could not be saved.")
            {
                said.TrySetResult();
            }
        };

        page.Rows[Resolution].Menu[1].Single(item => item.Text == "60%").Command.Execute(null);
        await said.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.Equal(("100%", SettingMark.None), (page.Rows[Resolution].Value, page.Rows[Resolution].Mark));
    }

    // A folder in the file's place stops the read; a file that is no entry can be read and not written.
    [Theory]
    [InlineData(true, "", "This page could not load its data.")]
    [InlineData(false, "100%", null)]
    public async Task AnEntryThatCannotBeReadOrWrittenCannotBeChanged(bool folder, string value, string? note)
    {
        await SetOwnAsync(new() { RenderScale = 0.6 });
        var file = Assert.Single(Directory.GetFiles(
            _workspace.Storage.PathOf(StorageLayout.Compat), "steam-*.json", SearchOption.AllDirectories));
        if (folder)
        {
            File.Delete(file);
            Directory.CreateDirectory(file);
        }
        else
        {
            await File.WriteAllTextAsync(file, "not an entry", Token);
        }

        var page = await OpenAsync();

        Assert.Equal(note ?? GraphicsTexts.RecordUnreadable, page.Note);
        Assert.False(page.CanReset);
        Assert.All(page.Rows, row => Assert.False(row.CanChange));
        Assert.Equal(value, page.Rows[Resolution].Value);
        Assert.Equal(folder, page.Rows[Resolution].Menu.Count == 0);
    }

    // The user's default takes the place of the reviewed value, which is then not recommended any more.
    [Theory]
    [InlineData(Resolution, "70%", "Use the default (70%)")]
    [InlineData(Limit, "30", "Use the default (30)")]
    [InlineData(Upscaling, "Plain", "Use the default (Plain)")]
    [InlineData(Shape, "16:9", "Use the default (16:9)")]
    public async Task ARowFollowsTheUsersDefaultOverTheReviewedValue(int row, string value, string first)
    {
        await ReviewAsync(Only(
            row,
            new() { RenderScale = 0.8, FrameRateCap = 40, MetalFx = MetalFxMode.Spatial, AspectRatio = AspectRatio.Ratio16x10 }));
        _workspace.UserDefaults.Saved = new()
        {
            Graphics = Only(
                row,
                new() { RenderScale = 0.7, FrameRateCap = 30, MetalFx = MetalFxMode.Off, AspectRatio = AspectRatio.Ratio16x9 }),
        };

        var shown = (await OpenAsync()).Rows[row];

        Assert.Equal((value, SettingMark.None), (shown.Value, shown.Mark));
        Assert.Equal(first, Assert.Single(shown.Menu[0]).Text);
    }

    // The controls and the language: the title's own value, the user's default, the reviewed value, the app's own.
    [Theory]
    [InlineData(Controls, false, false, false, "Shown", SettingMark.None, "Use the default (Shown)")]
    [InlineData(Controls, true, false, false, "Hidden", SettingMark.Recommended, "Use the recommended one (Hidden)")]
    [InlineData(Controls, true, true, false, "Shown", SettingMark.None, "Use the default (Shown)")]
    [InlineData(Controls, true, true, true, "Hidden", SettingMark.Own, "Use the default (Shown)")]
    [InlineData(Controls, true, false, true, "Hidden", SettingMark.Own, "Use the recommended one (Hidden)")]
    [InlineData(Language, false, false, false, "English (United States)", SettingMark.None, "Use the default (English (United States))")]
    [InlineData(Language, true, false, false, "Japanese (Japan)", SettingMark.Recommended, "Use the recommended one (Japanese (Japan))")]
    [InlineData(Language, true, true, false, "French (France)", SettingMark.None, "Use the default (French (France))")]
    [InlineData(Language, true, true, true, "German (Germany)", SettingMark.Own, "Use the default (French (France))")]
    public async Task TheControlsAndTheLanguageGoByTheOrderOfThePreferences(
        int row, bool reviewed, bool chosen, bool own, string value, SettingMark mark, string first)
    {
        if (reviewed)
        {
            await ReviewEntryAsync(new TitleEntry
            {
                Id = EntryId,
                Name = "Orchard",
                Play = new() { Controls = ControlsMode.Controller, Locale = "ja-JP" },
            });
        }

        if (chosen)
        {
            _workspace.UserDefaults.Saved = new()
            {
                Play = new() { Controls = ControlsMode.OnScreen, Locale = "fr-FR" },
            };
        }

        if (own)
        {
            await _workspace.Device.SaveAsync(
                new TitleEntry
                {
                    Id = EntryId,
                    Play = new() { Controls = ControlsMode.TouchOnly, Locale = "de-DE" },
                },
                Token);
        }

        var shown = (await OpenAsync()).Rows[row];

        Assert.Equal((value, mark), (shown.Value, shown.Mark));
        Assert.Equal(first, Assert.Single(shown.Menu[0]).Text);
        var ticked = Assert.Single(shown.Menu.SelectMany(section => section), item => item.IsChecked);
        Assert.Equal(own ? value : first, ticked.Text);
    }

    [Theory]
    [InlineData(Controls, "Hidden")]
    [InlineData(Language, "Japanese (Japan)")]
    public async Task ARowOfThePreferencesSetsTheTitlesOwnAndTakesItAway(int row, string text)
    {
        var page = await OpenAsync();

        await ChooseAsync(page, page.Rows[row].Menu[1].Single(item => item.Text == text));

        var play = (await _workspace.Compat.LoadAsync(_id, Token)).Device.Entry?.Play;
        Assert.Equal(
            row switch
            {
                Controls => new PlaySettings { Controls = ControlsMode.TouchOnly },
                _ => new PlaySettings { Locale = "ja-JP" },
            },
            play);
        Assert.Equal((text, SettingMark.Own), (page.Rows[row].Value, page.Rows[row].Mark));
        Assert.Equal(TitlePageTexts.SomeAreOwn(1), page.Note);

        await ChooseAsync(page, page.Rows[row].Menu[0][0]);

        Assert.Null((await _workspace.Compat.LoadAsync(_id, Token)).Device.Entry!.Play);
        Assert.False(page.CanReset);
    }

    // S8.6.7: the row shows the language in force, the phone's where nobody named one. A reviewed value and
    // the user's default go before it.
    [Theory]
    [InlineData(null, null, "Japanese (Japan)", "Use the default (Japanese (Japan))")]
    [InlineData("ko-KR", null, "Korean (Korea)", "Use the recommended one (Korean (Korea))")]
    [InlineData("ko-KR", "en-US", "English (United States)", "Use the default (English (United States))")]
    public async Task TheLanguageRowShowsThePhonesWhereNoneIsNamed(
        string? reviewed, string? all, string value, string first)
    {
        if (reviewed is not null)
        {
            var play = new PlaySettings { Locale = reviewed };
            await ReviewEntryAsync(new TitleEntry { Id = EntryId, Name = "Orchard", Play = play });
        }

        _workspace.UserDefaults.Saved = new() { Play = new() { Locale = all } };
        var page = new TitleSettingsViewModel(
            _id, "Orchard", _workspace.CompatOnPhone("ja-JP"), 120, null, new FakeNavigator(), _log);

        await page.LoadAsync(Token);

        Assert.Equal((value, first), (page.Rows[Language].Value, page.Rows[Language].Menu[0][0].Text));
    }

    // The settings with no more than the member that a row sets.
    private static GraphicsSettings Only(int row, GraphicsSettings all) => row switch
    {
        Resolution => new() { RenderScale = all.RenderScale },
        Limit => new() { FrameRateCap = all.FrameRateCap },
        WhenHot => new() { HeatPreset = all.HeatPreset },
        Upscaling => new() { MetalFx = all.MetalFx },
        _ => new() { AspectRatio = all.AspectRatio },
    };

    private async Task<TitleSettingsViewModel> OpenAsync(int refreshRate = 120, TitleId? id = null)
    {
        var page = new TitleSettingsViewModel(id ?? _id, "Orchard", _workspace.Compat, refreshRate, null, new FakeNavigator(), _log);
        await page.LoadAsync(Token);
        return page;
    }

    // The entry's command starts a save, which a load waits for.
    private static async Task ChooseAsync(TitleSettingsViewModel page, ShelfMenuItem item)
    {
        item.Command.Execute(null);
        await page.LoadAsync(Token);
    }

    private async Task<GraphicsSettings?> OwnAsync() =>
        (await _workspace.Compat.LoadAsync(_id, Token)).Device.Entry?.Graphics;

    private static TitleEntryId EntryId => new() { SteamAppId = AppId, Slug = "orchard" };

    private Task SetOwnAsync(GraphicsSettings graphics) =>
        _workspace.Device.SaveAsync(new TitleEntry { Id = EntryId, Graphics = graphics }, Token);

    private Task ReviewAsync(GraphicsSettings graphics) =>
        ReviewEntryAsync(new TitleEntry { Id = EntryId, Name = "Orchard", Graphics = graphics });

    private async Task ReviewEntryAsync(TitleEntry entry)
    {
        Directory.CreateDirectory(_workspace.BundledFolder);
        await File.WriteAllBytesAsync(
            Path.Combine(_workspace.BundledFolder, $"steam-{AppId}.json"),
            TitleEntryJson.Write(entry, CompatLayer.Bundled),
            Token);
    }
}
