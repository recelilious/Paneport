// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Heat;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Library;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The advanced settings of a title (<c>docs/design/native-pages.md</c> section 11).</summary>
public sealed class TitleAdvancedTests : IDisposable
{
    private const uint AppId = 4_100_000_601;
    private const string Programs = "How programs run";
    private const string Memory = "Translation memory";
    private const string Files = "Windows files";

    private readonly ImportWorkspace _workspace = new();
    private readonly RecordingLog _log = new();
    private readonly FakeNavigator _navigator = new();
    private readonly TitleId _id = TitleId.Steam(AppId);
    private TitleSettingsViewModel? _title;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static TitleEntryId EntryId => new() { SteamAppId = AppId, Slug = "orchard" };

    public void Dispose() => _workspace.Dispose();

    // The reviewed value goes before the user's default, and keeps its mark.
    [Theory]
    [InlineData(Programs, false, false, false, "Safe", SettingMark.None, "Use the default (Safe)")]
    [InlineData(Programs, false, true, false, "Faster", SettingMark.None, "Use the default (Faster)")]
    [InlineData(Programs, true, true, false, "Safe", SettingMark.Recommended, "Use the recommended one (Safe)")]
    [InlineData(Programs, true, true, true, "Faster", SettingMark.Own, "Use the recommended one (Safe)")]
    [InlineData(Memory, false, false, false, "Automatic", SettingMark.None, "Use the default (Automatic)")]
    [InlineData(Memory, false, true, false, "512 MB", SettingMark.None, "Use the default (512 MB)")]
    [InlineData(Memory, true, true, false, "256 MB", SettingMark.Recommended, "Use the recommended one (256 MB)")]
    [InlineData(Memory, true, true, true, "896 MB", SettingMark.Own, "Use the recommended one (256 MB)")]
    [InlineData(Files, false, false, false, "Shared", SettingMark.None, "Use the default (Shared)")]
    [InlineData(Files, false, true, false, "Its own", SettingMark.None, "Use the default (Its own)")]
    [InlineData(Files, true, true, false, "Shared", SettingMark.Recommended, "Use the recommended one (Shared)")]
    public async Task ARowGoesByTheOrderOfTheCompatibilityFields(
        string name, bool reviewed, bool chosen, bool own, string value, SettingMark mark, string first)
    {
        if (reviewed)
        {
            await ReviewAsync(new TitleEntry
            {
                Id = EntryId,
                Name = "Orchard",
                Translator = new Dictionary<string, string> { ["TSOEnabled"] = "1" },
                JitPoolMiB = 256,
                Prefix = PrefixMode.Shared,
            });
        }

        if (chosen)
        {
            _workspace.UserDefaults.Saved = new()
            {
                Translator = new Dictionary<string, string> { ["TSOEnabled"] = "0" },
                JitPoolMiB = 512,
                Prefix = PrefixMode.Isolated,
            };
        }

        if (own)
        {
            await SetOwnAsync(new TitleEntry
            {
                Id = EntryId,
                Translator = new Dictionary<string, string> { ["TSOEnabled"] = "0" },
                JitPoolMiB = 896,
            });
        }

        var row = Row(await OpenAsync(), name);

        Assert.Equal((value, mark, true), (row.Value, row.Mark, row.CanChange));
        Assert.Equal(first, row.Menu[0][0].Text);
        Assert.Equal(own ? value : first, Assert.Single(Entries(row), item => item.IsChecked).Text);
    }

    [Fact]
    public async Task ThePageHasOneGroupOfThreeRows()
    {
        var page = await OpenAsync();

        Assert.Equal("Advanced", page.Header);
        var group = Assert.Single(page.Groups);
        Assert.Equal("Compatibility", group.Header);
        Assert.Equal([Programs, Memory, Files], group.Rows.Select(row => row.Name));
        Assert.Equal(DefaultsTexts.ChangeOnlyWhenItFails, group.Footer);
    }

    // S8.5.23: it always uses the shared ones, so the player's default is no choice for it either.
    [Fact]
    public async Task TheCheckProgramHasNoRowForItsWindowsFiles()
    {
        _workspace.ReviewGameCheck(_workspace.BringGameCheck());
        await _workspace.Importer.PlaceGameCheckAsync();
        _workspace.UserDefaults.Saved = new UserDefaults { Prefix = PrefixMode.Isolated };

        var page = await OpenAsync(GameCheck.Id);

        Assert.Equal([Programs, Memory], Assert.Single(page.Groups).Rows.Select(row => row.Name));
        Assert.Equal(TitlePageTexts.AllFollow, _title!.Note);

        // The note of the title's page says "all of them" by this number.
        Assert.Equal(2, TitleAdvancedViewModel.RowsOf(isBuiltIn: true));
    }

    [Fact]
    public async Task TheFooterExplainsTheRecommendedMark()
    {
        await ReviewAsync(new TitleEntry { Id = EntryId, Name = "Orchard", JitPoolMiB = 300 });

        var page = await OpenAsync();

        Assert.Equal(
            $"{DefaultsTexts.ChangeOnlyWhenItFails} {TitlePageTexts.RecommendedExplained}",
            Assert.Single(page.Groups).Footer);
        Assert.Equal("300 MB", Row(page, Memory).Value);
    }

    [Fact]
    public async Task ATitlesOwnSafeIsStoredAndTheFirstEntryTakesTheKeyAway()
    {
        await SetOwnAsync(new TitleEntry
        {
            Id = EntryId,
            Translator = new Dictionary<string, string> { ["Multiblock"] = "0" },
        });
        var page = await OpenAsync();

        await ChooseAsync(page, Programs, "Safe");
        Assert.Equal(("1", "0"), await TranslatorAsync());
        Assert.Equal(SettingMark.Own, Row(page, Programs).Mark);

        await ChooseAsync(page, Programs, "Faster");
        Assert.Equal(("0", "0"), await TranslatorAsync());

        await ChooseAsync(page, Programs, "Use the default (Safe)");
        Assert.Equal((null, "0"), await TranslatorAsync());
        Assert.Equal(SettingMark.None, Row(page, Programs).Mark);
    }

    [Fact]
    public async Task TheMemoryIsSetAndTakenAway()
    {
        var page = await OpenAsync();

        await ChooseAsync(page, Memory, "512 MB");
        Assert.Equal(512, (await OwnAsync())!.JitPoolMiB);

        await ChooseAsync(page, Memory, "Use the default (Automatic)");
        Assert.Null((await OwnAsync())!.JitPoolMiB);
    }

    [Fact]
    public async Task WithoutNotedFilesAChoiceIsSavedAtOnce()
    {
        var page = await OpenAsync();
        Assert.Equal(
            ["Use the default (Shared)", "Shared", "Its own"],
            Entries(Row(page, Files)).Select(item => item.Text));

        await ChooseAsync(page, Files, "Its own");

        Assert.Null(page.Question);
        Assert.Equal(PrefixMode.Isolated, (await OwnAsync())!.Prefix);
        Assert.Equal(("Its own", SettingMark.Own), (Row(page, Files).Value, Row(page, Files).Mark));
    }

    // The device layer notes them at a title's first start.
    [Fact]
    public async Task NotedFilesAreChangedOnlyAfterAYes()
    {
        await SetOwnAsync(new TitleEntry { Id = EntryId, Prefix = PrefixMode.Shared });
        var page = await OpenAsync();
        var row = Row(page, Files);
        Assert.Equal(("Shared", SettingMark.None), (row.Value, row.Mark));
        Assert.Equal(["Shared", "Its own"], Entries(row).Select(item => item.Text));

        // What is in force already asks nothing.
        Choose(page, Files, "Shared");
        Assert.Null(page.Question);

        Choose(page, Files, "Its own");
        var question = page.Question!;
        Assert.Equal(
            ("Change its Windows files?", "Change", "Cancel", false),
            (question.Title, question.YesText, question.NoText, question.IsDestructive));
        Assert.StartsWith("Its saves stay in the old ones", question.Text, StringComparison.Ordinal);
        Assert.Equal(PrefixMode.Shared, (await OwnAsync())!.Prefix);

        question.No.Execute(null);
        await _title!.LoadAsync(Token);

        Assert.Null(page.Question);
        Assert.Equal(PrefixMode.Shared, (await OwnAsync())!.Prefix);
        Assert.Equal("Shared", Assert.Single(Entries(row), item => item.IsChecked).Text);

        Choose(page, Files, "Its own");
        page.Question!.Yes.Execute(null);
        await _title.LoadAsync(Token);

        Assert.Null(page.Question);
        Assert.Equal(PrefixMode.Isolated, (await OwnAsync())!.Prefix);
        Assert.Equal(("Its own", SettingMark.Own), (row.Value, row.Mark));
    }

    [Fact]
    public async Task AQuestionGoesWhenThePageIsLeft()
    {
        await SetOwnAsync(new TitleEntry { Id = EntryId, Prefix = PrefixMode.Shared });
        var page = await OpenAsync();
        Choose(page, Files, "Its own");

        page.NotifyHidden();

        Assert.Null(page.Question);
    }

    // A start between the reading and the choice has noted them, and only a yes moves them then.
    [Fact]
    public async Task FilesNotedSinceTheReadingStay()
    {
        var page = await OpenAsync();
        await SetOwnAsync(new TitleEntry { Id = EntryId, Prefix = PrefixMode.Shared });

        await ChooseAsync(page, Files, "Its own");

        Assert.Equal(PrefixMode.Shared, (await OwnAsync())!.Prefix);
    }

    [Fact]
    public async Task ShownAgainItReadsWhatHasChanged()
    {
        var page = await OpenAsync();
        await SetOwnAsync(new TitleEntry { Id = EntryId, Prefix = PrefixMode.Shared });

        page.NotifyHidden();
        page.NotifyShown();
        await page.Reload;

        Assert.Equal(["Shared", "Its own"], Entries(Row(page, Files)).Select(item => item.Text));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEntryThatCannotBeReadOrWrittenCannotBeChanged(bool folder)
    {
        await SetOwnAsync(new TitleEntry { Id = EntryId, JitPoolMiB = 512 });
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

        Assert.All(Assert.Single(page.Groups).Rows, row => Assert.False(Assert.IsType<SettingRowViewModel>(row).CanChange));
        Assert.Equal(folder, page.LoadError is not null);
        if (!folder)
        {
            Assert.Equal(GraphicsTexts.RecordUnreadable, Assert.Single(page.Groups).Footer);
        }
    }

    [Fact]
    public async Task TheNoteOfTheTitleCountsBothPages()
    {
        await SetOwnAsync(new TitleEntry
        {
            Id = EntryId,
            Graphics = new() { RenderScale = 0.6 },
            JitPoolMiB = 512,
            Translator = new Dictionary<string, string> { ["TSOEnabled"] = "0", ["Multiblock"] = "0" },
            Prefix = PrefixMode.Isolated,
        });
        await OpenAsync();

        Assert.Equal(TitlePageTexts.SomeAreOwn(4), _title!.Note);
    }

    // Noted files that are what the title would use anyway are no choice.
    [Fact]
    public async Task NotedFilesThatTheDefaultGivesAreNotCounted()
    {
        await SetOwnAsync(new TitleEntry { Id = EntryId, Prefix = PrefixMode.Shared });
        await OpenAsync();

        Assert.Equal(TitlePageTexts.AllFollow, _title!.Note);
        Assert.False(_title.CanReset);
    }

    [Fact]
    public async Task AllAreOwnOnlyWithEveryRowOfBothPages()
    {
        var all = new TitleEntry
        {
            Id = EntryId,
            Graphics = new()
            {
                RenderScale = 0.6,
                FrameRateCap = 120,
                HeatPreset = HeatPreset.Saving,
                MetalFx = MetalFxMode.Off,
                AspectRatio = AspectRatio.Screen,
            },
            Play = new()
            {
                Controls = ControlsMode.TouchOnly,
                Locale = "de-DE",
            },
            JitPoolMiB = 512,
            Translator = new Dictionary<string, string> { ["TSOEnabled"] = "0" },
        };
        await SetOwnAsync(all);
        await OpenAsync();
        Assert.Equal(TitlePageTexts.SomeAreOwn(9), _title!.Note);

        await SetOwnAsync(all with { Prefix = PrefixMode.Isolated });
        await OpenAsync();
        Assert.Equal(TitlePageTexts.AllAreOwn, _title!.Note);
    }

    [Fact]
    public async Task TheResetKeepsTheWindowsFilesAndTheOtherOptions()
    {
        await SetOwnAsync(new TitleEntry
        {
            Id = EntryId,
            Executable = new() { Path = "bin/game.exe" },
            Graphics = new() { RenderScale = 0.6 },
            Play = new() { Locale = "de-DE" },
            JitPoolMiB = 512,
            Translator = new Dictionary<string, string> { ["TSOEnabled"] = "0", ["Multiblock"] = "0" },
            Prefix = PrefixMode.Isolated,
        });
        await OpenAsync();
        Assert.True(_title!.CanReset);

        await _title.ResetCommand.ExecuteAsync(null);

        var own = (await OwnAsync())!;
        Assert.Equal((null, null, null), (own.Graphics, own.Play, own.JitPoolMiB));
        Assert.Equal((null, "0"), await TranslatorAsync());
        Assert.Equal((PrefixMode.Isolated, "bin/game.exe"), (own.Prefix, own.Executable!.Path));
        Assert.False(_title.CanReset);
        Assert.Equal(TitlePageTexts.SomeAreOwn(1), _title.Note);
    }

    [Fact]
    public async Task TheRowOfTheTitleOpensThePage()
    {
        await OpenAsync();
        var row = _title!.Advanced;

        Assert.Equal(("Advanced", RowKind.Page), (row.Name, row.Kind));
        row.Command!.Execute(null);

        Assert.IsType<TitleAdvancedViewModel>(_navigator.Pushed[^1]);
    }

    [Fact]
    public async Task TheRowsAreChineseForAChinesePlayer()
    {
        using var chinese = EnglishTexts.Chinese();
        await SetOwnAsync(new TitleEntry { Id = EntryId, Prefix = PrefixMode.Shared });
        var page = await OpenAsync();

        Assert.Equal("高级设定", page.Header);
        Assert.Equal("兼容", page.Groups[0].Header);
        Choose(page, "系统环境", "单独一份");
        Assert.Equal(("换一个系统环境？", "换", "取消"), (page.Question!.Title, page.Question.YesText, page.Question.NoText));
    }

    private static SettingRowViewModel Row(TitleAdvancedViewModel page, string name) =>
        SettingsPageTests.Row<SettingRowViewModel>(page, name);

    private static IEnumerable<ShelfMenuItem> Entries(SettingRowViewModel row) => row.Menu.SelectMany(section => section);

    private static void Choose(TitleAdvancedViewModel page, string name, string text) =>
        Entries(Row(page, name)).Single(item => item.Text == text).Command.Execute(null);

    // The entry's command starts a save, which a load waits for.
    private async Task ChooseAsync(TitleAdvancedViewModel page, string name, string text)
    {
        Choose(page, name, text);
        await _title!.LoadAsync(Token);
    }

    // A title's page and the advanced page that its row opens.
    private async Task<TitleAdvancedViewModel> OpenAsync(TitleId? id = null)
    {
        var isBuiltIn = _workspace.Importer.IsGameCheck(id ?? _id);
        _title = new TitleSettingsViewModel(
            id ?? _id, "Orchard", _workspace.Compat, 120, null, _navigator, _log, isBuiltIn: isBuiltIn);
        await _title.LoadAsync(Token);
        var page = new TitleAdvancedViewModel(_title, _title.Graphics, null, _log);
        page.NotifyShown();
        await page.LoadAsync(Token);
        return page;
    }

    private async Task<TitleEntry?> OwnAsync() => (await _workspace.Compat.LoadAsync(_id, Token)).Device.Entry;

    private async Task<(string? Tso, string? Multiblock)> TranslatorAsync()
    {
        var translator = (await OwnAsync())!.Translator;
        return (translator?.GetValueOrDefault("TSOEnabled"), translator?.GetValueOrDefault("Multiblock"));
    }

    private Task SetOwnAsync(TitleEntry entry) => _workspace.Device.SaveAsync(entry, Token);

    private async Task ReviewAsync(TitleEntry entry)
    {
        Directory.CreateDirectory(_workspace.BundledFolder);
        await File.WriteAllBytesAsync(
            Path.Combine(_workspace.BundledFolder, $"steam-{AppId}.json"),
            TitleEntryJson.Write(entry, CompatLayer.Bundled),
            Token);
    }
}
