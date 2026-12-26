// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Heat;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Library;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests;

// S8.4.1 and S8.4.2: the player's graphics settings of a title, which go to the device layer.
public sealed class GameGraphicsViewModelTests : IDisposable
{
    private readonly ImportWorkspace _workspace = new();
    private readonly RecordingLog _log = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task ATitleWithoutSettingsShowsFullResolutionAndNoLimit()
    {
        var page = await OpenAsync(await _workspace.ImportAsync("Orchard", "clean"), 120);

        Assert.Equal("Orchard", page.Header);
        Assert.Equal("Full resolution", page.SelectedResolution!.Name);
        Assert.False(page.Upscales);
        Assert.Equal("No limit", page.SelectedFrameRate!.Name);
        Assert.True(page.CanChange);
        Assert.False(page.IsChanged);
        Assert.False(page.ResetCommand.CanExecute(null));
        Assert.Empty(page.Problem);
    }

    // The limits are the divisors of the rate, from half of it down to 24, after "No limit".
    [Theory]
    [InlineData(120.0, new[] { 0, 60, 40, 30, 24 })]
    [InlineData(60.0, new[] { 0, 30 })]
    [InlineData(59.94, new[] { 0, 30 })]
    [InlineData(0.0, new[] { 0 })]
    public async Task TheLimitsDivideTheScreensRefreshRate(double refreshRate, int[] expected)
    {
        var page = await OpenAsync(await _workspace.ImportAsync("Orchard", "clean"), refreshRate);

        Assert.Equal(expected, page.FrameRates.Select(option => (int)option.Value));
    }

    [Fact]
    public async Task EachChangeIsSavedAtOnceAndTheResetTakesThemBack()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        var before = (await _workspace.Compat.LoadAsync(id, Token)).Device.Entry!;
        var page = await OpenAsync(id, 120);

        page.SelectedResolution = page.Resolutions.Single(option => option.Value == 0.6);
        page.Upscales = true;
        page.SelectedFrameRate = page.FrameRates.Single(option => option.Value == 40);
        await page.Saved;

        var saved = (await _workspace.Compat.LoadAsync(id, Token)).Device.Entry!;
        Assert.Equal(
            new GraphicsSettings { RenderScale = 0.6, MetalFx = MetalFxMode.Spatial, FrameRateCap = 40 }, saved.Graphics);
        Assert.Equal(before.Executable, saved.Executable);
        Assert.Equal(before.Drm, saved.Drm);
        Assert.Equal("60% of the resolution", page.SelectedResolution!.Name);
        Assert.Equal("40 frames per second", page.SelectedFrameRate!.Name);
        Assert.True(page.IsChanged);

        await page.ResetCommand.ExecuteAsync(null);

        Assert.Null((await _workspace.Compat.LoadAsync(id, Token)).Device.Entry!.Graphics);
        Assert.Equal(1, page.SelectedResolution!.Value);
        Assert.False(page.Upscales);
        Assert.Equal(0, page.SelectedFrameRate!.Value);
        Assert.False(page.IsChanged);
    }

    // Loading the page changes no file, and a change writes no setting that the player left alone.
    [Fact]
    public async Task OnlyTheChangedSettingIsWritten()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        var page = await OpenAsync(id, 120);
        await page.Saved;
        Assert.Null((await _workspace.Compat.LoadAsync(id, Token)).Device.Entry!.Graphics);

        page.SelectedFrameRate = page.FrameRates.Single(option => option.Value == 60);
        await page.Saved;

        Assert.Equal(new GraphicsSettings { FrameRateCap = 60 }, (await _workspace.Compat.LoadAsync(id, Token)).Device.Entry!.Graphics);
    }

    // A value that the page does not offer stays selectable, and a limit that the session would leave out
    // says so.
    [Fact]
    public async Task ValuesThatThePageDoesNotOfferAreShown()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        await _workspace.Device.UpdateAsync(
            id, entry => entry! with { Graphics = new GraphicsSettings { RenderScale = 0.667, FrameRateCap = 50 } }, Token);

        var page = await OpenAsync(id, 120);

        Assert.Equal("66.7% of the resolution", page.SelectedResolution!.Name);
        Assert.Equal(7, page.Resolutions.Count);
        Assert.Equal("50 frames per second (does not fit this screen, not used)", page.SelectedFrameRate!.Name);
        Assert.True(page.IsChanged);
    }

    // A Steam title that was never classified has no entry of its own, so the first change makes one,
    // without a classification.
    [Fact]
    public async Task ASteamTitleWithoutAnEntryGetsOne()
    {
        var id = TitleId.Steam(4_100_000_500);
        var page = await OpenAsync(id, 120);

        page.SelectedResolution = page.Resolutions.Single(option => option.Value == 0.5);
        await page.Saved;

        var entry = (await _workspace.Compat.LoadAsync(id, Token)).Device.Entry!;
        Assert.Equal(new GraphicsSettings { RenderScale = 0.5 }, entry.Graphics);
        Assert.Null(entry.Drm);
        Assert.Empty(page.Problem);
    }

    // A missing setting falls back to the reviewed one, so "No limit" over a reviewed limit is stored as
    // the refresh rate, and the page then shows no limit.
    [Fact]
    public async Task NoLimitWinsOverAReviewedLimit()
    {
        const uint AppId = 4_100_000_501;
        Directory.CreateDirectory(_workspace.BundledFolder);
        await File.WriteAllBytesAsync(
            Path.Combine(_workspace.BundledFolder, $"steam-{AppId}.json"),
            TitleEntryJson.Write(
                new TitleEntry
                {
                    Id = new TitleEntryId { SteamAppId = AppId, Slug = "orchard" },
                    Name = "Orchard",
                    Graphics = new GraphicsSettings { FrameRateCap = 30, RenderScale = 0.8 },
                },
                CompatLayer.Bundled),
            Token);
        var id = TitleId.Steam(AppId);
        var page = await OpenAsync(id, 120);
        Assert.Equal(30, page.SelectedFrameRate!.Value);
        Assert.False(page.IsChanged);

        page.SelectedFrameRate = page.FrameRates[0];
        await page.Saved;

        var title = await _workspace.Compat.LoadAsync(id, Token);
        Assert.Equal(new GraphicsSettings { FrameRateCap = 120 }, title.Device.Entry!.Graphics);
        Assert.Equal("orchard", title.Device.Entry.Id.Slug);
        Assert.Equal(0.8, title.Effective.RenderScale);
        Assert.Equal("No limit", page.SelectedFrameRate!.Name);
        Assert.True(page.IsChanged);
    }

    // A folder where the store writes its temporary file makes the save fail.
    [Fact]
    public async Task AFailedSaveShowsWhatTheNextLaunchUses()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        var page = await OpenAsync(id, 120);
        var file = Assert.Single(Directory.GetFiles(_workspace.Storage.PathOf(StorageLayout.Compat), "local-*.json", SearchOption.AllDirectories));
        Directory.CreateDirectory(file + ".tmp");

        page.Upscales = true;
        await page.Saved;

        Assert.False(page.Upscales);
        Assert.Equal("The change could not be saved.", page.Problem);
        Assert.Null((await _workspace.Compat.LoadAsync(id, Token)).Device.Entry!.Graphics);

        Directory.Delete(file + ".tmp");
        page.Upscales = true;
        await page.Saved;

        Assert.True(page.Upscales);
        Assert.Empty(page.Problem);
    }

    [Fact]
    public async Task ATitleWhoseEntryIsMissingCannotBeChanged()
    {
        var id = TitleId.Local("nowhere");
        var page = await OpenAsync(id, 120);

        Assert.False(page.CanChange);
        Assert.NotEmpty(page.Problem);

        page.Upscales = true;
        await page.Saved;

        Assert.Null((await _workspace.Compat.LoadAsync(id, Token)).Device.Entry);
    }

    // S8.4.6: the title's heat preset is stored only when the player chose one.
    [Fact]
    public async Task AHeatPresetIsStoredOnlyWhileItIsNotTheApps()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        var page = await OpenAsync(id, 120);
        Assert.Equal(
            ["Use the app's setting", "Power saving", "Balanced", "Performance", "Custom"],
            page.HeatPresets.Select(choice => choice.Name));
        Assert.Null(page.SelectedHeatPreset!.Preset);
        Assert.False(page.IsChanged);

        page.SelectedHeatPreset = page.HeatPresets[1];
        await page.Saved;
        Assert.Equal(
            new GraphicsSettings { HeatPreset = HeatPreset.Saving },
            (await _workspace.Compat.LoadAsync(id, Token)).Device.Entry!.Graphics);
        Assert.Equal(HeatPreset.Saving, (await OpenAsync(id, 120)).SelectedHeatPreset!.Preset);
        Assert.True(page.IsChanged);

        page.SelectedHeatPreset = page.HeatPresets[0];
        await page.Saved;

        Assert.Null((await _workspace.Compat.LoadAsync(id, Token)).Device.Entry!.Graphics);
        Assert.False(page.IsChanged);
    }

    // S8.4.7: a chosen shape is the player's own, the screen's too, which so goes before a reviewed one.
    [Fact]
    public async Task AChosenShapeOfThePictureIsSaved()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        var page = await OpenAsync(id, 120);
        Assert.Equal(["Fill the screen", "16:9", "16:10", "4:3"], page.AspectRatios.Select(choice => choice.Name));
        var beside = "Black beside the picture";
        Assert.Equal(["", beside, beside, beside], page.AspectRatios.Select(choice => choice.Description));
        Assert.Equal(AspectRatio.Screen, page.SelectedAspectRatio!.Shape);

        page.SelectedAspectRatio = page.AspectRatios[1];
        await page.Saved;

        Assert.Equal(
            new GraphicsSettings { AspectRatio = AspectRatio.Ratio16x9 },
            (await _workspace.Compat.LoadAsync(id, Token)).Device.Entry!.Graphics);
        Assert.Equal(AspectRatio.Ratio16x9, (await OpenAsync(id, 120)).SelectedAspectRatio!.Shape);
        Assert.True(page.IsChanged);

        page.SelectedAspectRatio = page.AspectRatios[0];
        await page.Saved;

        Assert.Equal(
            new GraphicsSettings { AspectRatio = AspectRatio.Screen },
            (await _workspace.Compat.LoadAsync(id, Token)).Device.Entry!.Graphics);
    }

    private async Task<GameGraphicsViewModel> OpenAsync(TitleId id, double refreshRate)
    {
        var page = new GameGraphicsViewModel(id, "Orchard", _workspace.Compat, refreshRate, _log);
        await page.LoadAsync(Token);
        Assert.Null(page.LoadError);
        return page;
    }
}
