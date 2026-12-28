// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Compat;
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
        await _kept.KeepTouchAsync(_id, TouchMouseMode.Trackpad);

        var entry = (await OwnAsync())!;
        Assert.Equal(
            new PlaySettings { Locale = "ja-JP", Controls = ControlsMode.TouchOnly, Touch = TouchMouseMode.Trackpad },
            entry.Play);
        Assert.Equal(new GraphicsSettings { RenderScale = 0.6 }, entry.Graphics);
    }

    [Fact]
    public async Task DirectTouchesTakeTheOwnValueAway()
    {
        await _kept.KeepTouchAsync(_id, TouchMouseMode.Trackpad);
        Assert.Equal(TouchMouseMode.Trackpad, (await OwnAsync())!.Play!.Touch);

        await _kept.KeepTouchAsync(_id, TouchMouseMode.Direct);
        Assert.Null((await OwnAsync())!.Play);
    }

    [Fact]
    public async Task WithADefaultOfTheTrackpadDirectTouchesAreStored()
    {
        _workspace.UserDefaults.Saved = new() { Play = new() { Touch = TouchMouseMode.Trackpad } };

        await _kept.KeepTouchAsync(_id, TouchMouseMode.Direct);
        Assert.Equal(TouchMouseMode.Direct, (await OwnAsync())!.Play!.Touch);

        await _kept.KeepTouchAsync(_id, TouchMouseMode.Trackpad);
        Assert.Null((await OwnAsync())!.Play);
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
        Assert.False(await _kept.KeepTouchAsync(_id, TouchMouseMode.Trackpad));

        Assert.Equal(newer, await File.ReadAllBytesAsync(file, Token));
        Assert.Equal([LogLevel.Warning, LogLevel.Warning], _log.Lines.Select(line => line.Level));
    }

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
