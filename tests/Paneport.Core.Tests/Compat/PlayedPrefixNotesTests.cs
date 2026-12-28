// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Settings;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Library;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Compat;

/// <summary>
/// The notes of played titles' Windows files (<c>docs/design/compat-db.md</c>), and the two pages that wait for
/// them.
/// </summary>
public sealed class PlayedPrefixNotesTests : IDisposable
{
    private const uint AppId = 4_100_000_602;

    private readonly ImportWorkspace _workspace = new();
    private readonly RecordingLog _log = new();
    private readonly FakeSettingsStore _settings = new();
    private readonly Uses _uses = new();
    private readonly TitleId _id = TitleId.Steam(AppId);
    private readonly PlayedPrefixNotes _notes;

    public PlayedPrefixNotesTests()
    {
        _notes = NotesOf(_uses, _settings);
        _uses.Played(_id);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static TitleEntryId EntryId => new() { SteamAppId = AppId, Slug = "orchard" };

    private string FileOfTheTitle => Path.Combine(_workspace.Storage.PathOf(StorageLayout.Compat), $"{_id}.json");

    private bool FirstPassIsDone
    {
        get => _settings.Saved?.PrefixesNoted == true;
        set => _settings.Saved = AppSettings.Default with { PrefixesNoted = value };
    }

    public void Dispose() => _workspace.Dispose();

    // The real stores as they are on a phone after the update: the title has its entry from the classifier, and the
    // build on which it was played kept no times.
    [Fact]
    public async Task ATitlePlayedBeforeTheTimesWereKeptStaysWithItsSaves()
    {
        var folder = _workspace.Storage.PathOf(StorageLayout.Settings);
        using var settings = new FileSettingsStore(folder, new PhysicalFileSystem(), _log);
        using var uses = new FileLastUsedStore(folder, new PhysicalFileSystem(), TimeProvider.System, _log);
        await SetOwnAsync(new() { Id = EntryId, Drm = new() { SteamApi = true, SteamStub = false, Ceg = CegStatus.Unknown } });

        Assert.Empty(await NotesOf(uses, settings).NoteAsync());
        _workspace.UserDefaults.Saved = new() { Prefix = PrefixMode.Isolated };

        Assert.Equal(PrefixMode.Shared, (await _workspace.Compat.LoadAsync(_id, Token)).Effective.Prefix);
        Assert.Equal((true, "orchard"), ((await EntryAsync())!.Drm!.SteamApi, (await EntryAsync())!.Id.Slug));
        Assert.True((await settings.LoadAsync(Token)).PrefixesNoted);
        Assert.Equal("Noted the Windows files of 1 titles.", Assert.Single(_log.Lines).Message);
    }

    [Fact]
    public async Task ATitleThatComesAfterTheFirstPassFollowsTheDefaultUntilItsFirstStart()
    {
        _uses.Clear();
        Assert.Empty(await _notes.NoteAsync());
        Assert.True(FirstPassIsDone);
        await SetOwnAsync(new() { Id = EntryId });

        Assert.Empty(await _notes.NoteAsync());

        Assert.Null((await EntryAsync())!.Prefix);
        Assert.Empty(_log.Lines);
    }

    // The folder of its own says where the saves lie, and not the user's default or a reviewed value that came later.
    [Theory]
    [InlineData(false, false, PrefixMode.Shared)]
    [InlineData(false, true, PrefixMode.Shared)]
    [InlineData(true, false, PrefixMode.Isolated)]
    [InlineData(true, true, PrefixMode.Isolated)]
    public async Task APlayedTitleGetsTheFilesInWhichItRan(bool hasOwnFiles, bool firstPassIsDone, PrefixMode ranIn)
    {
        var other = hasOwnFiles ? PrefixMode.Shared : PrefixMode.Isolated;
        FirstPassIsDone = firstPassIsDone;
        _workspace.UserDefaults.Saved = new() { Prefix = other };
        await ReviewAsync(other);
        if (hasOwnFiles)
        {
            MakeOwnFiles();
        }

        Assert.Empty(await _notes.NoteAsync());

        Assert.Equal((ranIn, "orchard"), ((await EntryAsync())!.Prefix, (await EntryAsync())!.Id.Slug));
    }

    // Nobody knows whether it was ever started, so the review counts where there is one.
    [Theory]
    [InlineData(null, false, PrefixMode.Shared)]
    [InlineData(PrefixMode.Isolated, false, PrefixMode.Isolated)]
    [InlineData(PrefixMode.Shared, true, PrefixMode.Isolated)]
    public async Task ATitleOfWhichOnlyAnEntryIsLeftIsNotedToo(PrefixMode? reviewed, bool hasOwnFiles, PrefixMode noted)
    {
        _uses.Clear();
        await SetOwnAsync(new() { Id = EntryId });
        if (reviewed is { } value)
        {
            await ReviewAsync(value);
        }

        if (hasOwnFiles)
        {
            MakeOwnFiles();
        }

        Assert.Empty(await _notes.NoteAsync());

        Assert.Equal(noted, (await EntryAsync())!.Prefix);
    }

    [Fact]
    public async Task APlayedTitleWithoutAnEntryGetsOne()
    {
        Assert.Empty(await _notes.NoteAsync());

        var entry = (await EntryAsync())!;
        Assert.Equal((PrefixMode.Shared, "steam-4100000602"), (entry.Prefix, entry.Id.Slug));
    }

    // The file of the times is damaged, so it may have held a start of any title.
    [Fact]
    public async Task WhereTheTimesCannotBeReadEveryTitleWithAnEntryIsNoted()
    {
        FirstPassIsDone = true;
        var folder = _workspace.Storage.PathOf(StorageLayout.Settings);
        await File.WriteAllTextAsync(Path.Combine(folder, FileLastUsedStore.FileName), "not the times", Token);
        using var uses = new FileLastUsedStore(folder, new PhysicalFileSystem(), TimeProvider.System, _log);
        await SetOwnAsync(new() { Id = EntryId });

        Assert.Empty(await NotesOf(uses, _settings).NoteAsync());

        Assert.Equal(PrefixMode.Shared, (await EntryAsync())!.Prefix);
    }

    [Fact]
    public async Task AnEntryWithoutTheFieldGetsItAndKeepsTheRest()
    {
        await SetOwnAsync(new() { Id = EntryId, Graphics = new() { RenderScale = 0.6 }, JitPoolMiB = 512 });

        await _notes.NoteAsync();

        var entry = (await EntryAsync())!;
        Assert.Equal(
            (PrefixMode.Shared, 0.6, 512, "orchard"),
            (entry.Prefix, entry.Graphics!.RenderScale, entry.JitPoolMiB, entry.Id.Slug));
    }

    [Fact]
    public async Task ANotedValueStays()
    {
        await ReviewAsync(PrefixMode.Shared);
        await SetOwnAsync(new() { Id = EntryId, Prefix = PrefixMode.Isolated });

        Assert.Empty(await _notes.NoteAsync());

        Assert.Equal(PrefixMode.Isolated, (await EntryAsync())!.Prefix);
        Assert.Empty(_log.Lines);
    }

    [Fact]
    public async Task ATitleThatWasNeverPlayedGetsNothing()
    {
        _uses.Clear();
        _uses.Arrived(_id);

        Assert.Empty(await _notes.NoteAsync());

        Assert.False(File.Exists(FileOfTheTitle));
    }

    [Fact]
    public async Task AnEntryThatThisBuildCannotReadStaysAsItIs()
    {
        await SetOwnAsync(new() { Id = EntryId });
        await File.WriteAllTextAsync(FileOfTheTitle, "not an entry", Token);

        Assert.Empty(await _notes.NoteAsync());

        Assert.Equal("not an entry", await File.ReadAllTextAsync(FileOfTheTitle, Token));
    }

    // A folder in the temporary file's place stops the write, one in the file's place the read.
    [Theory]
    [InlineData(".tmp")]
    [InlineData("")]
    public async Task ANoteThatCannotBeWrittenIsSaidByItsTypeAloneAndTriedAgain(string blocked)
    {
        Directory.CreateDirectory(FileOfTheTitle + blocked);

        Assert.Equal([_id], await _notes.NoteAsync());

        Assert.False(FirstPassIsDone);
        var line = Assert.Single(_log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.StartsWith("Noting the Windows files of 1 titles failed with ", line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(AppId.ToString(System.Globalization.CultureInfo.InvariantCulture), line.Message, StringComparison.Ordinal);
        Directory.Delete(FileOfTheTitle + blocked);
        Assert.Empty(await _notes.NoteAsync());
        Assert.Equal(PrefixMode.Shared, (await EntryAsync())!.Prefix);
        Assert.True(FirstPassIsDone);
    }

    // Without the mark the next pass would take a title for an old one that came after this pass.
    [Fact]
    public async Task ThatTheFirstPassIsDoneMustBeStored()
    {
        _settings.SaveFailure = new IOException();

        Assert.Equal([PlayedPrefixNotes.Unknown], await _notes.NoteAsync());

        _settings.SaveFailure = null;
        Assert.Empty(await _notes.NoteAsync());
        Assert.True(FirstPassIsDone);
    }

    [Fact]
    public async Task EntriesThatCannotBeListedCountAsAFailure()
    {
        await SetOwnAsync(new() { Id = EntryId });
        using (new FileStream(FileOfTheTitle, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal([PlayedPrefixNotes.Unknown], await _notes.NoteAsync());
        }

        Assert.False(FirstPassIsDone);
    }

    [Fact]
    public async Task TheStartNotesAfterTheTimesWereRead()
    {
        var fakes = new FakeServices();
        var gate = _uses.Hold();
        var start = new AppStart(fakes.Memory, (_, _) => new NoTimer(), prefixNotes: _notes);

        // It does not wait for them.
        Assert.True(start.TryStart());
        Assert.False(File.Exists(FileOfTheTitle));
        gate.SetResult();

        // Nothing but the start asks for the notes here.
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!File.Exists(FileOfTheTitle))
        {
            Assert.True(DateTime.UtcNow < until, "The note was not written in time.");
            await Task.Delay(10, Token);
        }

        Assert.Equal(PrefixMode.Shared, (await EntryAsync())!.Prefix);
    }

    [Fact]
    public async Task ADefaultChangedRightAfterTheStartWaitsForTheNotes()
    {
        var gate = _uses.Hold();
        _ = _notes.NoteAsync();
        var page = await OpenDefaultsAsync();

        Choose(page, "Windows files", "Its own");
        Assert.False(page.Saved.IsCompleted);
        Assert.Null(_workspace.UserDefaults.Saved.Prefix);
        gate.SetResult();
        await page.Saved;

        Assert.Equal(PrefixMode.Isolated, _workspace.UserDefaults.Saved.Prefix);
        Assert.Equal(PrefixMode.Shared, (await EntryAsync())!.Prefix);
        Assert.Equal(PrefixMode.Shared, (await _workspace.Compat.LoadAsync(_id, Token)).Effective.Prefix);
    }

    // The change would move the title, so it is not stored; taking the default away is such a change too.
    [Theory]
    [InlineData(null, "Its own")]
    [InlineData(PrefixMode.Isolated, "Shared")]
    public async Task ADefaultIsNotChangedWhileANoteCannotBeWritten(PrefixMode? before, string choice)
    {
        _workspace.UserDefaults.Saved = new() { Prefix = before };
        Directory.CreateDirectory(FileOfTheTitle + ".tmp");
        var page = await OpenDefaultsAsync();

        Choose(page, "Windows files", choice);
        await page.Saved;

        Assert.Equal((before, 0), (_workspace.UserDefaults.Saved.Prefix, _workspace.UserDefaults.SaveCount));
        Assert.Equal(SettingsTexts.SaveFailed, page.Groups[0].Footer);

        // Another default does not move the title.
        Choose(page, "Translation memory", "512 MB");
        await page.Saved;
        Assert.Equal(512, _workspace.UserDefaults.Saved.JitPoolMiB);
    }

    [Fact]
    public async Task TheAdvancedPageOfSuchATitleAsks()
    {
        var gate = _uses.Hold();
        var (title, page) = await OpenAdvancedAsync();
        var loading = page.LoadAsync(Token);

        // Nothing can be chosen before the notes are there.
        Assert.False(Files(page).CanChange);
        Assert.Empty(Files(page).Menu);
        gate.SetResult();
        await loading;

        Assert.Equal(["Shared", "Its own"], Files(page).Menu.SelectMany(section => section).Select(item => item.Text));
        Files(page).Menu[0][1].Command.Execute(null);
        Assert.Equal(DefaultsTexts.ChangeFilesQuestion, page.Question!.Title);
        await title.LoadAsync(Token);
        Assert.Equal(PrefixMode.Shared, (await EntryAsync())!.Prefix);
    }

    [Fact]
    public async Task TheFilesStayWhileThisTitlesNoteCannotBeWritten()
    {
        Directory.CreateDirectory(FileOfTheTitle + ".tmp");
        var (_, page) = await OpenAdvancedAsync();

        await page.LoadAsync(Token);

        Assert.False(Files(page).CanChange);
        Assert.Equal(GraphicsTexts.SaveFailed, page.Groups[0].Footer);
    }

    private static SettingRowViewModel Files(TitleAdvancedViewModel page) =>
        Shelf.SettingsPageTests.Row<SettingRowViewModel>(page, "Windows files");

    private static void Choose(DefaultsPageViewModel page, string name, string text) =>
        Shelf.SettingsPageTests.Row<SettingRowViewModel>(page, name).Menu.SelectMany(section => section)
            .Single(item => item.Text == text).Command.Execute(null);

    private async Task<DefaultsPageViewModel> OpenDefaultsAsync()
    {
        var page = new DefaultsPageViewModel(_workspace.UserDefaults, _settings, 120, _notes, new FakeNavigator(), _log);
        await page.LoadAsync(Token);
        return page;
    }

    // A title's page and its advanced page, shown and not loaded yet.
    private async Task<(TitleSettingsViewModel Title, TitleAdvancedViewModel Page)> OpenAdvancedAsync()
    {
        var title = new TitleSettingsViewModel(_id, "Orchard", _workspace.Compat, 120, _notes, new FakeNavigator(), _log);
        await title.LoadAsync(Token);
        var page = new TitleAdvancedViewModel(title, title.Graphics, _notes, _log);
        page.NotifyShown();
        return (title, page);
    }

    private PlayedPrefixNotes NotesOf(ILastUsedStore uses, ISettingsStore settings) =>
        new(_workspace.Compat, uses, settings, _workspace.Importer.HasOwnWindowsFiles, _log);

    // What a start of the title in Windows files of its own leaves.
    private void MakeOwnFiles() =>
        Directory.CreateDirectory(Path.Combine(_workspace.Storage.PathOf(StorageLayout.Prefixes), _id.ToString()));

    private async Task<TitleEntry?> EntryAsync() => (await _workspace.Device.LoadAsync(_id, Token)).Entry;

    private Task SetOwnAsync(TitleEntry entry) => _workspace.Device.SaveAsync(entry, Token);

    private Task ReviewAsync(PrefixMode prefix)
    {
        Directory.CreateDirectory(_workspace.BundledFolder);
        return File.WriteAllBytesAsync(
            Path.Combine(_workspace.BundledFolder, $"steam-{AppId}.json"),
            TitleEntryJson.Write(new TitleEntry { Id = EntryId, Name = "Orchard", Prefix = prefix }, CompatLayer.Bundled),
            Token);
    }

    private sealed class NoTimer : IDisposable
    {
        public void Dispose()
        {
        }
    }

    // The times of use as a test sets them; their reading can be held.
    private sealed class Uses : ILastUsedStore
    {
        private readonly Dictionary<TitleId, LastUse> _uses = [];

        public Uses() => Gate.SetResult();

        public event EventHandler? Changed
        {
            add
            {
            }

            remove
            {
            }
        }

        public TaskCompletionSource Gate { get; private set; } = new();

        public IReadOnlyDictionary<TitleId, LastUse> Snapshot =>
            Gate.Task.IsCompletedSuccessfully ? _uses : new Dictionary<TitleId, LastUse>();

        public bool ReadFailed => false;

        public TaskCompletionSource Hold() => Gate = new();

        public void Played(TitleId id) => _uses[id] = new(DateTimeOffset.UnixEpoch, null);

        public void Arrived(TitleId id) => _uses[id] = new(null, DateTimeOffset.UnixEpoch);

        public void Clear() => _uses.Clear();

        public Task LoadAsync(CancellationToken cancellationToken) => Gate.Task.WaitAsync(cancellationToken);

        public Task PlayedAsync(TitleId id) => Task.CompletedTask;

        public Task ArrivedAsync(TitleId id) => Task.CompletedTask;

        public Task RemovedAsync(TitleId id, PrefixMode? prefix) => Task.CompletedTask;

        public Task ForgetAsync(IReadOnlyCollection<TitleId> ids) => Task.CompletedTask;
    }
}
