// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Heat;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Library;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Compat;

/// <summary>
/// The user's choice to start a Steam title without Steam, the device entry's <c>withoutSteam</c>
/// (C-0008 sections 2 and 5), and the writers of that entry, each of which has to keep it. The
/// classifier, a start and a removal hold it in their own tests.
/// </summary>
public sealed class WithoutSteamTests : IDisposable
{
    private const uint AppId = 4_100_000_680;

    private readonly ImportWorkspace _workspace = new();
    private readonly RecordingLog _log = new();
    private readonly TitleId _id = TitleId.Steam(AppId);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static TitleEntryId EntryId => new() { SteamAppId = AppId, Slug = "orchard" };

    private string FileOfTheTitle => Path.Combine(_workspace.Storage.PathOf(StorageLayout.Compat), $"{_id}.json");

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task ChoosingKeepsEveryOtherMemberAndTakingItBackLeavesTheEntryAsItWas()
    {
        await _workspace.Device.SaveAsync(FullEntry(), Token);
        var before = await File.ReadAllTextAsync(FileOfTheTitle, Token);

        Assert.True(await _workspace.Compat.ChooseWithoutSteamAsync(_id, chosen: true, Token));

        var chosen = JsonNode.Parse(await File.ReadAllTextAsync(FileOfTheTitle, Token))!.AsObject();
        Assert.True((bool)chosen["withoutSteam"]!);
        chosen.Remove("withoutSteam");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(before), chosen));
        Assert.True((await _workspace.Compat.LoadAsync(_id, Token)).Effective.WithoutSteam);

        Assert.True(await _workspace.Compat.ChooseWithoutSteamAsync(_id, chosen: false, Token));

        Assert.Equal(before, await File.ReadAllTextAsync(FileOfTheTitle, Token));
        Assert.False((await _workspace.Compat.LoadAsync(_id, Token)).Effective.WithoutSteam);
    }

    [Theory]
    [InlineData(false, "steam-4100000680")]
    [InlineData(true, "orchard")]
    public async Task ATitleWithoutAnEntryGetsOneForTheChoiceAlone(bool reviewed, string slug)
    {
        if (reviewed)
        {
            await ReviewAsync();
        }

        Assert.True(await _workspace.Compat.ChooseWithoutSteamAsync(_id, chosen: false, Token));
        Assert.False(File.Exists(FileOfTheTitle));

        Assert.True(await _workspace.Compat.ChooseWithoutSteamAsync(_id, chosen: true, Token));

        Assert.Equal(
            new TitleEntry { Id = new TitleEntryId { SteamAppId = AppId, Slug = slug }, WithoutSteam = true },
            await OwnAsync());
    }

    [Theory]
    [InlineData("""{ "schemaVersion": 2 }""", true)]
    [InlineData("""{ "schemaVersion": 2 }""", false)]
    [InlineData("""{ "schemaVersion": 1, "id": { "steamAppId": 4100000680, "slug": "orchard" }, "later": 1 }""", true)]
    [InlineData("not an entry", true)]
    public async Task AnEntryThatThisBuildCannotReadStaysAsItIs(string content, bool chosen)
    {
        await File.WriteAllTextAsync(FileOfTheTitle, content, Token);

        Assert.False(await _workspace.Compat.ChooseWithoutSteamAsync(_id, chosen, Token));

        Assert.Equal(content, await File.ReadAllTextAsync(FileOfTheTitle, Token));
    }

    [Fact]
    public async Task AProgramThatTheUserAddedCannotChooseIt()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        var entry = (await _workspace.Device.LoadAsync(id, Token)).Entry!;

        await Assert.ThrowsAsync<ArgumentException>(
            () => _workspace.Compat.ChooseWithoutSteamAsync(id, chosen: true, Token));
        await Assert.ThrowsAsync<ArgumentException>(
            () => _workspace.Device.SaveAsync(entry with { WithoutSteam = true }, Token));

        Assert.Null((await _workspace.Device.LoadAsync(id, Token)).Entry!.WithoutSteam);
    }

    [Fact]
    public async Task FalseInAFileReadsAsNotChosenAndIsNotWrittenBack()
    {
        await File.WriteAllTextAsync(
            FileOfTheTitle,
            """{ "schemaVersion": 1, "id": { "steamAppId": 4100000680, "slug": "orchard" }, "withoutSteam": false }""",
            Token);

        var title = await _workspace.Compat.LoadAsync(_id, Token);

        Assert.Equal(TitleEntryStatus.Loaded, title.Device.Status);
        Assert.False(title.Effective.WithoutSteam);

        await _workspace.Device.UpdateAsync(_id, entry => entry! with { Prefix = PrefixMode.Shared }, Token);

        var written = await File.ReadAllTextAsync(FileOfTheTitle, Token);
        Assert.DoesNotContain("withoutSteam", written, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"yes\"")]
    [InlineData("1")]
    [InlineData("null")]
    public void AnotherValueThanTrueOrFalseIsRefused(string value)
    {
        var json = $$"""
            { "schemaVersion": 1, "id": { "steamAppId": 4100000680, "slug": "orchard" }, "withoutSteam": {{value}} }
            """;

        var result = TitleEntryJson.Read(Encoding.UTF8.GetBytes(json), CompatLayer.Device);

        Assert.Equal(TitleEntryStatus.Rejected, result.Status);
        Assert.Equal(CompatRule.Type, Assert.Single(result.Problems).Rule);
    }

    [Fact]
    public void TheChoiceChangesNeitherTheClassificationNorTheLaunchPath()
    {
        bool?[] markers = [null, false, true];
        CegStatus?[] reviewedCegs = [null, CegStatus.No, CegStatus.Unknown, CegStatus.Yes];
        var seen = new HashSet<LaunchDecision>();
        foreach (var steamApi in markers)
        {
            foreach (var steamStub in markers)
            {
                foreach (var ceg in reviewedCegs)
                {
                    foreach (var named in new[] { false, true })
                    {
                        var bundled = new TitleEntry
                        {
                            Id = EntryId,
                            Executable = named ? new() { Path = "bin/game.exe" } : null,
                            Drm = new() { Ceg = ceg },
                        };
                        var device = new TitleEntry
                        {
                            Id = EntryId,
                            Drm = new() { SteamApi = steamApi, SteamStub = steamStub, Ceg = CegStatus.Unknown },
                        };

                        var without = CompatPrecedence.Merge(_id, bundled, device);
                        var with = CompatPrecedence.Merge(_id, bundled, device with { WithoutSteam = true });

                        Assert.Equal((false, true), (without.WithoutSteam, with.WithoutSteam));
                        Assert.Equal(
                            (without.Launch, without.Drm, without.Executable?.Path, without.ReviewedClassification),
                            (with.Launch, with.Drm, with.Executable?.Path, with.ReviewedClassification));
                        Assert.Equal(
                            LaunchRule.Decide(TitleSource.Steam, without.Drm),
                            LaunchRule.Decide(TitleSource.Steam, with.Drm));
                        seen.Add(with.Launch);
                    }
                }
            }
        }

        // The cases reach every path that a Steam title can have.
        Assert.Equal(
            [LaunchDecision.Unclassified, LaunchDecision.Direct, LaunchDecision.Dock],
            seen.Order());
    }

    // The merge takes layers that passed their checks, and takes the choice from nowhere else.
    [Fact]
    public void TheChoiceCountsForASteamTitleAndFromTheDeviceLayerAlone()
    {
        var local = TestEntries.Local() with { WithoutSteam = true };

        Assert.False(CompatPrecedence.Merge(TestEntries.LocalId, null, local).WithoutSteam);
        var reviewed = new TitleEntry { Id = EntryId, WithoutSteam = true };
        Assert.False(CompatPrecedence.Merge(_id, reviewed, null).WithoutSteam);
    }

    [Fact]
    public async Task ASettingKeptFromTheMenuInAGameKeepsTheChoice()
    {
        var kept = new TitlePlaySettings(_workspace.Compat, _log, _workspace.Presets);
        var used = TitleControlPresets.Default.Gamepad;
        await _workspace.Compat.ChooseWithoutSteamAsync(_id, chosen: true, Token);

        Assert.True(await kept.KeepControlsAsync(_id, shown: false));
        Assert.NotNull(await kept.KeepPresetAsync(_id, used, used.Preset with { Size = 80 }));
        var library = new ControlPresetLibrary(_workspace.Compat, _workspace.Presets, _log);
        Assert.True(await library.UseKindAsync(_id, ControlPresetKind.KeyboardMouse));

        var entry = (await OwnAsync())!;
        Assert.Equal(ControlsMode.TouchOnly, entry.Play!.Controls);
        Assert.NotNull(entry.ControlPresets!.Gamepad);
        Assert.Equal(ControlPresetKind.KeyboardMouse, entry.ControlPresets.Kind);
        Assert.True(entry.WithoutSteam);
    }

    [Fact]
    public async Task TheGraphicsPageAndItsResetKeepTheChoice()
    {
        await _workspace.Compat.ChooseWithoutSteamAsync(_id, chosen: true, Token);
        var page = new GameGraphicsViewModel(_id, "Orchard", _workspace.Compat, 120, _log);
        await page.LoadAsync(Token);
        Assert.False(page.IsChanged);

        page.Upscales = true;
        await page.Saved;

        var changed = (await OwnAsync())!;
        Assert.Equal((MetalFxMode.Spatial, true), (changed.Graphics!.MetalFx, changed.WithoutSteam));

        await page.ResetCommand.ExecuteAsync(null);

        Assert.Equal((null, true), ((await OwnAsync())!.Graphics, (await OwnAsync())!.WithoutSteam));
    }

    [Fact]
    public async Task UseTheDefaultsForAllLeavesTheChoice()
    {
        await _workspace.Compat.ChooseWithoutSteamAsync(_id, chosen: true, Token);
        var page = await OpenSettingsAsync();

        // The choice is no setting of the page: there is nothing to take away.
        Assert.False(page.CanReset);

        page.Rows[0].Menu[1].Single(item => item.Text == "60%").Command.Execute(null);
        await page.LoadAsync(Token);
        Assert.Equal((0.6, true), ((await OwnAsync())!.Graphics!.RenderScale, (await OwnAsync())!.WithoutSteam));

        await page.ResetCommand.ExecuteAsync(null);

        var entry = (await OwnAsync())!;
        Assert.Null(entry.Graphics);
        Assert.True(entry.WithoutSteam);
    }

    [Fact]
    public async Task TheAdvancedPageKeepsTheChoice()
    {
        await _workspace.Compat.ChooseWithoutSteamAsync(_id, chosen: true, Token);
        var settings = await OpenSettingsAsync();
        var page = new TitleAdvancedViewModel(settings, settings.Graphics, null, _log);
        page.NotifyShown();
        await page.LoadAsync(Token);

        // Each row of the page writes: how programs run, translation memory, the Windows files.
        (string Row, string Entry)[] choices =
            [("How programs run", "Faster"), ("Translation memory", "512 MB"), ("Windows files", "Its own")];
        foreach (var (name, text) in choices)
        {
            Shelf.SettingsPageTests.Row<SettingRowViewModel>(page, name).Menu[1].Single(item => item.Text == text)
                .Command.Execute(null);
            page.Question?.Yes.Execute(null);
            await page.LoadAsync(Token);
        }

        var entry = (await OwnAsync())!;
        Assert.Equal((512, PrefixMode.Isolated), (entry.JitPoolMiB, entry.Prefix));
        Assert.NotNull(entry.Translator);
        Assert.True(entry.WithoutSteam);
    }

    [Fact]
    public async Task NotingTheWindowsFilesKeepsTheChoice()
    {
        await _workspace.Compat.ChooseWithoutSteamAsync(_id, chosen: true, Token);
        var folder = _workspace.Storage.PathOf(StorageLayout.Settings);
        using var uses = new FileLastUsedStore(folder, new PhysicalFileSystem(), TimeProvider.System, _log);
        var notes = new PlayedPrefixNotes(
            _workspace.Compat, uses, new FakeSettingsStore(), _workspace.Importer.HasOwnWindowsFiles, _log);

        Assert.Empty(await notes.NoteAsync());

        var entry = (await OwnAsync())!;
        Assert.Equal((PrefixMode.Shared, true), (entry.Prefix, entry.WithoutSteam));
    }

    // Every member that a Steam title's device entry may hold, the choice aside.
    private static TitleEntry FullEntry() => new()
    {
        Id = EntryId,
        Name = "Orchard",
        Executable = new() { Path = "bin/game.exe", WorkingDirectory = "bin", Arguments = ["--quiet"] },
        Architecture = TitleArchitecture.X64,
        Drm = new() { SteamApi = true, SteamStub = false, SteamAppIdFile = false, Ceg = CegStatus.Unknown },
        GraphicsApi = [GraphicsApi.Direct3D11],
        Runtimes = ["vcredist-v14-x64"],
        MemoryEstimateMiB = 2048,
        JitPoolMiB = 512,
        Translator = new Dictionary<string, string> { ["TSOEnabled"] = "0" },
        Graphics = new() { RenderScale = 0.6, HeatPreset = HeatPreset.Saving },
        HelperPolicy = new() { BlockedExecutables = ["report.exe"] },
        Prefix = PrefixMode.Isolated,
        TouchLayout = "standard",
        ControlPresets = new() { Gamepad = new() { TouchMouse = true } },
        Play = new() { Locale = "de-DE" },
    };

    private async Task<TitleEntry?> OwnAsync() => (await _workspace.Device.LoadAsync(_id, Token)).Entry;

    private async Task<TitleSettingsViewModel> OpenSettingsAsync()
    {
        var page = new TitleSettingsViewModel(_id, "Orchard", _workspace.Compat, 120, null, new FakeNavigator(), _log);
        await page.LoadAsync(Token);
        return page;
    }

    private Task ReviewAsync() => File.WriteAllBytesAsync(
        Path.Combine(_workspace.BundledFolder, $"steam-{AppId}.json"),
        TitleEntryJson.Write(new TitleEntry { Id = EntryId, Name = "Orchard" }, CompatLayer.Bundled),
        Token);
}
