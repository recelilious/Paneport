// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Compat;

/// <summary>What the menu in a game keeps as a title's own settings (C-0008 section 5).</summary>
public sealed class TitlePlaySettingsTests : IDisposable
{
    private const uint AppId = 4_100_000_700;

    private readonly ImportWorkspace _workspace = new();
    private readonly RecordingLog _log = new();
    private readonly TitleId _id = TitleId.Steam(AppId);
    private readonly TitlePlaySettings _kept;

    public TitlePlaySettingsTests() => _kept = new(_workspace.Compat, _log);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _workspace.Dispose();

    [Theory]
    [InlineData(null, true)]
    [InlineData(ControlsMode.Auto, true)]
    [InlineData(ControlsMode.OnScreen, true)]
    [InlineData(ControlsMode.Controller, false)]
    [InlineData(ControlsMode.TouchOnly, false)]
    public void TheOnScreenControlsShowUnlessTheChoiceIsWithoutThem(ControlsMode? controls, bool shown) =>
        Assert.Equal(shown, TitlePlaySettings.ShowsOnScreenControls(controls));

    [Fact]
    public async Task HidingStoresTouchOnlyAndShowingAgainLeavesNothingBehind()
    {
        Assert.True(await _kept.KeepControlsAsync(_id, shown: false));
        Assert.Equal(new PlaySettings { Controls = ControlsMode.TouchOnly }, (await OwnAsync())!.Play);

        Assert.True(await _kept.KeepControlsAsync(_id, shown: true));
        Assert.Null((await OwnAsync())!.Play);
    }

    [Fact]
    public async Task WithADefaultThatHidesShownIsStoredAndHiddenTakesItAway()
    {
        _workspace.UserDefaults.Saved = new() { Play = new() { Controls = ControlsMode.TouchOnly } };

        await _kept.KeepControlsAsync(_id, shown: true);
        Assert.Equal(ControlsMode.Auto, (await OwnAsync())!.Play!.Controls);

        await _kept.KeepControlsAsync(_id, shown: false);
        Assert.Null((await OwnAsync())!.Play);
    }

    [Fact]
    public async Task AReviewedChoiceWithoutTheControlsIsOverruledByAuto()
    {
        await ReviewAsync(new() { Controls = ControlsMode.Controller });

        await _kept.KeepControlsAsync(_id, shown: true);

        Assert.Equal(ControlsMode.Auto, (await OwnAsync())!.Play!.Controls);
    }

    [Fact]
    public async Task TheOtherMembersStay()
    {
        await _workspace.Device.SaveAsync(
            new TitleEntry
            {
                Id = new TitleEntryId { SteamAppId = AppId, Slug = "orchard" },
                Play = new() { Locale = "ja-JP" },
                Graphics = new() { RenderScale = 0.6 },
            },
            Token);

        await _kept.KeepControlsAsync(_id, shown: false);

        var entry = (await OwnAsync())!;
        Assert.Equal(
            new PlaySettings { Locale = "ja-JP", Controls = ControlsMode.TouchOnly },
            entry.Play);
        Assert.Equal(new GraphicsSettings { RenderScale = 0.6 }, entry.Graphics);
    }

    [Theory]
    [InlineData(false, "steam-4100000700")]
    [InlineData(true, "orchard")]
    public async Task ASteamTitleWithoutAnEntryGetsOne(bool reviewed, string slug)
    {
        if (reviewed)
        {
            await ReviewAsync(new());
        }

        Assert.True(await _kept.KeepControlsAsync(_id, shown: false));

        Assert.Equal(new TitleEntryId { SteamAppId = AppId, Slug = slug }, (await OwnAsync())!.Id);
    }

    [Fact]
    public async Task ALocalTitleWithoutAnEntryGetsNone()
    {
        var id = TitleId.Local("lantern");

        Assert.False(await _kept.KeepControlsAsync(id, shown: false));

        Assert.Null((await _workspace.Compat.LoadAsync(id, Token)).Device.Entry);
    }

    [Fact]
    public async Task OfTwoChangesAtOnceTheNewestStands()
    {
        var first = _kept.KeepControlsAsync(_id, shown: false);
        var second = _kept.KeepControlsAsync(_id, shown: true);

        var results = await Task.WhenAll(first, second);

        Assert.Equal([true, true], results);

        Assert.Null((await OwnAsync())!.Play);
    }

    [Fact]
    public async Task AStoreThatFailsSaysSoInTheLogWithoutAPathAndTheNextChangeWorks()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        var file = Assert.Single(Directory.GetFiles(
            _workspace.Storage.PathOf(StorageLayout.Compat), "local-*.json", SearchOption.AllDirectories));
        Directory.CreateDirectory(file + ".tmp");

        Assert.False(await _kept.KeepControlsAsync(id, shown: false));

        var line = Assert.Single(_log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.DoesNotContain(_workspace.Root, line.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(".tmp", line.Message, StringComparison.Ordinal);
        Assert.EndsWith("Exception.", line.Message, StringComparison.Ordinal);

        Directory.Delete(file + ".tmp");
        Assert.True(await _kept.KeepControlsAsync(id, shown: false));
        Assert.Equal(ControlsMode.TouchOnly, (await _workspace.Compat.LoadAsync(id, Token)).Device.Entry!.Play!.Controls);
    }

    [Fact]
    public async Task AFileThatThisBuildCannotReadStaysAsItIs()
    {
        // A newer build wrote it.
        var newer = Encoding.UTF8.GetBytes(
            $$"""{ "schemaVersion": 2, "id": { "steamAppId": {{AppId}}, "slug": "orchard" }, "prefix": "isolated" }""");
        var file = Path.Combine(_workspace.Storage.PathOf(StorageLayout.Compat), $"steam-{AppId}.json");
        await File.WriteAllBytesAsync(file, newer, Token);

        Assert.False(await _kept.KeepControlsAsync(_id, shown: false));

        Assert.Equal(newer, await File.ReadAllBytesAsync(file, Token));
        Assert.Equal([LogLevel.Warning], _log.Lines.Select(line => line.Level));
    }

    // Each layer below the title's own gives what takes the own value away: the user's defaults, then the reviewed
    // entry, then the app's own, which is off for a gamepad and on for keys.
    [Theory]
    [InlineData(ControlPresetKind.Gamepad, null, null, false)]
    [InlineData(ControlPresetKind.KeyboardMouse, null, null, true)]
    [InlineData(ControlPresetKind.Gamepad, null, true, true)]
    [InlineData(ControlPresetKind.Gamepad, false, true, false)]
    [InlineData(ControlPresetKind.Gamepad, true, false, true)]
    public async Task AValueOfTheTouchMouseThatTheTitleWouldHaveAnywayLeavesNothingBehind(
        ControlPresetKind kind, bool? user, bool? reviewed, bool without)
    {
        static ControlPresetSettings? settings(ControlPresetKind kind, bool? on) => on is null ? null
            : kind == ControlPresetKind.Gamepad ? new() { Gamepad = new() { TouchMouse = on } }
            : new() { KeyboardMouse = new() { TouchMouse = on } };
        _workspace.UserDefaults.Saved = new() { ControlPresets = settings(kind, user) };
        await ReviewEntryAsync(new()
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = "orchard" },
            Name = "Orchard",
            ControlPresets = settings(kind, reviewed),
        });

        Assert.True(await _kept.KeepTouchMouseAsync(_id, kind, !without));
        Assert.Equal(!without, (await OwnAsync())!.ControlPresets!.Of(kind)!.TouchMouse);

        Assert.True(await _kept.KeepTouchMouseAsync(_id, kind, without));
        Assert.Null((await OwnAsync())!.ControlPresets);
    }

    [Fact]
    public async Task AChangedShippedPresetBecomesOneOfTheTitlesOwnWhichTheNextChangeWrites()
    {
        var kept = WithPresets();
        var used = TitleControlPresets.Default.Gamepad;
        var changed = used.Preset with { Size = 80 };

        var now = await kept.KeepPresetAsync(_id, used, changed);

        Assert.NotNull(now);
        var own = Assert.Single(await _workspace.Presets.ListAsync(_id, Token));
        Assert.Equal((now.Name, "Full screen 2", 80), (own.Id, own.Preset.Name, own.Preset.Size));
        Assert.Equal((false, "Full screen 2"), (now.TouchMouse, now.Preset.Name));
        Assert.Equal(new ControlPresetChoice { Preset = own.Id }, (await OwnAsync())!.ControlPresets!.Gamepad);
        Assert.Empty(await _workspace.Presets.ListAsync(null, Token));

        var again = await kept.KeepPresetAsync(_id, now, now.Preset with { Strength = 40 });

        Assert.Equal(own.Id, again!.Name);
        var written = Assert.Single(await _workspace.Presets.ListAsync(_id, Token));
        Assert.Equal((own.Id, "Full screen 2", 80, 40), (written.Id, written.Preset.Name, written.Preset.Size, written.Preset.Strength));
    }

    // A preset that the title's file does not name is of no use, and each further change would leave one more.
    [Fact]
    public async Task ANewPresetThatNothingCouldNameGoesAgain()
    {
        var kept = WithPresets();
        var used = TitleControlPresets.Default.Gamepad;
        var own = await kept.KeepPresetAsync(_id, used, used.Preset with { Size = 80 });
        var file = Assert.Single(Directory.GetFiles(
            _workspace.Storage.PathOf(StorageLayout.Compat), $"steam-{AppId}.json", SearchOption.AllDirectories));
        Directory.CreateDirectory(file + ".tmp");

        Assert.Null(await kept.KeepPresetAsync(_id, used, used.Preset with { Size = 70 }));
        Assert.Equal(own!.Name, Assert.Single(await _workspace.Presets.ListAsync(_id, Token)).Id);

        // The one that the file names already is written all the same, and stays.
        Assert.Null(await kept.KeepPresetAsync(_id, own, own.Preset with { Size = 60 }));
        Assert.Equal(60, Assert.Single(await _workspace.Presets.ListAsync(_id, Token)).Preset.Size);
    }

    [Fact]
    public async Task ANameThatASharedPresetHasIsNotFree()
    {
        var used = TitleControlPresets.Default.Gamepad;
        await _workspace.Presets.SaveAsync(
            new OwnPreset(ControlPresetNames.NewOwn(), null, used.Preset with { Name = "Full screen 2" }), Token);

        var now = await WithPresets().KeepPresetAsync(_id, used, used.Preset with { Size = 80 });

        Assert.Equal("Full screen 3", now!.Preset.Name);
    }

    [Fact]
    public async Task ASharedPresetIsCopiedUnderAFreeNameAndStaysAsItIs()
    {
        var shared = new OwnPreset(
            ControlPresetNames.NewOwn(), null, TitleControlPresets.Default.KeyboardMouse.Preset with { Name = "Lantern" });
        await _workspace.Presets.SaveAsync(shared, Token);
        await _workspace.Presets.SaveAsync(
            new OwnPreset(ControlPresetNames.NewOwn(), _id, shared.Preset with { Name = "Lantern 2" }), Token);

        var now = await WithPresets().KeepPresetAsync(
            _id, new UsedControlPreset(shared.Id, shared.Preset, true), shared.Preset with { Size = 70 });

        Assert.Equal("Lantern 3", now!.Preset.Name);
        Assert.Equal(100, Assert.Single(await _workspace.Presets.ListAsync(null, Token)).Preset.Size);
        Assert.Equal(now.Name, (await OwnAsync())!.ControlPresets!.KeyboardMouse!.Preset);
        Assert.Null((await OwnAsync())!.ControlPresets!.Gamepad);
    }

    [Theory]
    [InlineData("abcdefghijklmnopqrst", "abcdefghijklmnopqr 2")]
    [InlineData("abcdefghijklmnopq\U0001F350z", "abcdefghijklmnopq 2")]
    public async Task ALongNameIsCutToFitItsNumber(string name, string expected)
    {
        var used = TitleControlPresets.Default.Gamepad;

        var now = await WithPresets().KeepPresetAsync(_id, used, used.Preset with { Name = name });

        Assert.Equal(expected, now!.Preset.Name);
    }

    [Fact]
    public async Task ForATitlesFileThatCannotBeReadNoPresetIsWritten()
    {
        var file = Path.Combine(_workspace.Storage.PathOf(StorageLayout.Compat), $"steam-{AppId}.json");
        await File.WriteAllTextAsync(file, """{ "schemaVersion": 2 }""", Token);
        var used = TitleControlPresets.Default.Gamepad;

        Assert.Null(await WithPresets().KeepPresetAsync(_id, used, used.Preset with { Size = 80 }));

        Assert.Empty(await _workspace.Presets.ListAsync(_id, Token));
        Assert.Equal("""{ "schemaVersion": 2 }""", await File.ReadAllTextAsync(file, Token));
    }

    [Fact]
    public async Task APresetThatCannotBeStoredGivesNullAndOneLineWithoutAPath()
    {
        // A file stands where the folder of the presets would be made.
        await File.WriteAllTextAsync(
            Path.Combine(_workspace.Storage.PathOf(StorageLayout.Controls), _id.ToString()), "", Token);
        var used = TitleControlPresets.Default.Gamepad;

        Assert.Null(await WithPresets().KeepPresetAsync(_id, used, used.Preset with { Size = 80 }));

        var line = Assert.Single(_log.Lines);
        Assert.DoesNotContain(_workspace.Root, line.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Null(await OwnAsync());
    }

    [Fact]
    public async Task ThatTheTouchMouseWasExplainedIsNotedAndAStoreThatFailsIsNotFatal()
    {
        var settings = new FakeSettingsStore { SaveFailure = new IOException() };
        var kept = new TitlePlaySettings(_workspace.Compat, _log, settings: settings);
        await kept.NoteTouchMouseExplainedAsync();
        Assert.Single(_log.Lines);

        settings.SaveFailure = null;
        await kept.NoteTouchMouseExplainedAsync();

        Assert.True(settings.Saved!.TouchMouseExplained);
    }

    private TitlePlaySettings WithPresets() => new(_workspace.Compat, _log, _workspace.Presets);

    private Task ReviewEntryAsync(TitleEntry entry) => File.WriteAllBytesAsync(
        Path.Combine(_workspace.BundledFolder, $"steam-{AppId}.json"),
        TitleEntryJson.Write(entry, CompatLayer.Bundled),
        Token);

    private async Task<TitleEntry?> OwnAsync() => (await _workspace.Compat.LoadAsync(_id, Token)).Device.Entry;

    private async Task ReviewAsync(PlaySettings play)
    {
        var entry = new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = "orchard" },
            Name = "Orchard",
            Play = play == new PlaySettings() ? null : play,
        };
        await File.WriteAllBytesAsync(
            Path.Combine(_workspace.BundledFolder, $"steam-{AppId}.json"),
            TitleEntryJson.Write(entry, CompatLayer.Bundled),
            Token);
    }
}
