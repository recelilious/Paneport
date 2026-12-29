// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Controls;

// The user's own presets on the device (C-0008 section 7, C-0004 section 4).
public sealed class ControlPresetStoreTests : IDisposable
{
    private static readonly TitleId s_orchard = TitleId.Local("copper-orchard");
    private static readonly TitleId s_harbor = TitleId.Steam(4100000900);

    private readonly TemporaryFolder _folder = new();
    private readonly FailingFileSystem _files = new();
    private readonly RecordingLog _log = new();
    private readonly ControlPresetStore _store;

    public ControlPresetStoreTests() => _store = new(_folder.Path, _files, _log);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task APresetBelongsToOneTitleOrToAll()
    {
        var mine = await SaveAsync(s_orchard, "Mine");
        var other = await SaveAsync(s_harbor, "Other");
        var shared = await SaveAsync(null, "Shared");

        Assert.Equal(["Mine"], await NamesAsync(s_orchard));
        Assert.Equal(["Other"], await NamesAsync(s_harbor));
        Assert.Equal(["Shared"], await NamesAsync(null));
        Assert.Equal(mine.Id, (await _store.FindAsync(mine.Id, s_orchard, Token))?.Id);
        Assert.Null(await _store.FindAsync(other.Id, s_orchard, Token));
        Assert.Null((await _store.FindAsync(shared.Id, s_orchard, Token))!.Title);
        Assert.Null(await _store.FindAsync("full-screen", s_orchard, Token));
        Assert.Empty(_log.Lines);
    }

    [Fact]
    public async Task TheListHasThePresetsInTheOrderInWhichTheyWereMade()
    {
        var names = Enumerable.Range(1, 6).Select(number => $"Preset {number}").ToArray();
        foreach (var name in names)
        {
            await SaveAsync(s_orchard, name);

            // The ids of one millisecond have no order.
            await Task.Delay(2, Token);
        }

        Assert.Equal(names, await NamesAsync(s_orchard));
    }

    [Fact]
    public async Task ASaveTakesThePlaceOfTheOldFile()
    {
        var saved = await SaveAsync(s_orchard, "Before");

        await _store.SaveAsync(saved with { Preset = saved.Preset with { Name = "After" } }, Token);

        Assert.Equal(["After"], await NamesAsync(s_orchard));
        Assert.Single(Directory.GetFiles(_folder.Path, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ASaveThatFailsLeavesTheOldFile()
    {
        var saved = await SaveAsync(s_orchard, "Before");
        _files.BeforeWrite = path =>
        {
            // The phone is full after the first bytes.
            File.WriteAllText(path, "PP1-");
            throw new IOException("The test fails this write.");
        };

        await Assert.ThrowsAsync<IOException>(
            () => _store.SaveAsync(saved with { Preset = saved.Preset with { Name = "After" } }, Token));

        Assert.Equal(["Before"], await NamesAsync(s_orchard));
        Assert.Single(Directory.GetFiles(_folder.Path, "*", SearchOption.AllDirectories));
    }

    // Nothing that is damaged or newer is lost: another version of the app may read it.
    [Theory]
    [InlineData("PP1-0A00000000\n")]
    [InlineData("PP2-0A00000000\n")]
    [InlineData("")]
    [InlineData("果园")]
    public async Task AFileThatCannotBeReadCountsAsMissingAndStays(string content)
    {
        var saved = await SaveAsync(s_orchard, "Orchard keys");
        var file = Directory.GetFiles(_folder.Path, saved.Id + "*", SearchOption.AllDirectories).Single();
        await File.WriteAllTextAsync(file, content, Token);
        await SaveAsync(s_orchard, "Another");

        Assert.Null(await _store.FindAsync(saved.Id, s_orchard, Token));
        Assert.Equal(["Another"], await NamesAsync(s_orchard));
        Assert.Equal(content, await File.ReadAllTextAsync(file, Token));
        Assert.All(_log.Lines, line => Assert.Equal(LogLevel.Warning, line.Level));
        Assert.Equal(2, _log.Lines.Count);
    }

    // It has a length of its own to be refused by, so that nothing of it is read.
    [Fact]
    public async Task AFileThatIsTooLongIsNotRead()
    {
        var saved = await SaveAsync(s_orchard, "Orchard keys");
        var file = Directory.GetFiles(_folder.Path, saved.Id + "*", SearchOption.AllDirectories).Single();
        await File.WriteAllTextAsync(file, new string('0', ControlPresetCode.MaxTextLength + 1), Token);
        _files.BeforeRead = _ => Assert.Fail("The file was read.");

        Assert.Null(await _store.FindAsync(saved.Id, s_orchard, Token));

        Assert.Equal("A control preset cannot be read (TooLong) and counts as missing.", Assert.Single(_log.Lines).Message);
        Assert.True(File.Exists(file));
    }

    // The message of the system can hold the path.
    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public async Task AFileThatTheSystemCannotReadCountsAsMissingAndStays(Type failure)
    {
        var saved = await SaveAsync(s_orchard, "Orchard keys");
        _files.BeforeRead = path => throw (Exception)Activator.CreateInstance(failure, path)!;

        Assert.Null(await _store.FindAsync(saved.Id, s_orchard, Token));

        Assert.Equal(
            $"Reading a control preset failed with {failure.Name}; it counts as missing.", Assert.Single(_log.Lines).Message);
        _files.BeforeRead = null;
        Assert.Equal(["Orchard keys"], await NamesAsync(s_orchard));
    }

    // No log holds the name that the user gave a preset (C-0008 section 7), nor its id.
    [Fact]
    public async Task TheLogSaysNothingAboutAPreset()
    {
        var saved = await SaveAsync(s_orchard, "Orchard keys");
        var file = Directory.GetFiles(_folder.Path, saved.Id + "*", SearchOption.AllDirectories).Single();
        await File.WriteAllTextAsync(file, "PP1-0A00000000", Token);
        await _store.ListAsync(s_orchard, Token);
        File.Delete(file);
        Directory.CreateDirectory(file);
        await _store.ListAsync(s_orchard, Token);

        Assert.Equal("A control preset cannot be read (Damaged) and counts as missing.", Assert.Single(_log.Lines).Message);
    }

    [Fact]
    public async Task ASharedPresetKeepsItsIdAndLeavesItsTitle()
    {
        var saved = await SaveAsync(s_orchard, "Orchard keys");

        await _store.ShareAsync(saved.Id, s_orchard, Token);

        Assert.Empty(await NamesAsync(s_orchard));
        Assert.Equal(["Orchard keys"], await NamesAsync(null));
        Assert.Null((await _store.FindAsync(saved.Id, s_orchard, Token))!.Title);
        Assert.NotNull(await _store.FindAsync(saved.Id, s_harbor, Token));
        Assert.False(_store.HasAnyOf(s_orchard));
    }

    [Fact]
    public async Task ADeletedPresetIsGoneAndTheOthersStay()
    {
        var mine = await SaveAsync(s_orchard, "Mine");
        await SaveAsync(s_orchard, "Second");
        var shared = await SaveAsync(null, "Shared");

        await _store.DeleteAsync(mine.Id, s_orchard, Token);
        await _store.DeleteAsync(shared.Id, null, Token);

        Assert.Equal(["Second"], await NamesAsync(s_orchard));
        Assert.Empty(await NamesAsync(null));
    }

    // Also what a newer version wrote, because the title is gone.
    [Fact]
    public async Task ATitlesPresetsAreDeletedTogether()
    {
        await SaveAsync(s_orchard, "Mine");
        var newer = await SaveAsync(s_orchard, "Newer");
        await File.WriteAllTextAsync(
            Directory.GetFiles(_folder.Path, newer.Id + "*", SearchOption.AllDirectories).Single(), "PP2-0A00000000", Token);
        await SaveAsync(s_harbor, "Other");
        await SaveAsync(null, "Shared");
        Assert.True(_store.HasAnyOf(s_orchard));

        await _store.DeleteAllOfAsync(s_orchard, Token);
        await _store.DeleteAllOfAsync(s_orchard, Token);

        Assert.False(_store.HasAnyOf(s_orchard));
        Assert.Equal(["Other"], await NamesAsync(s_harbor));
        Assert.Equal(["Shared"], await NamesAsync(null));
        Assert.Equal(2, Directory.GetFiles(_folder.Path, "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public async Task AFileThatIsNoPresetsIsLeftAlone()
    {
        await SaveAsync(s_orchard, "Mine");
        var folder = Directory.GetDirectories(_folder.Path).Single();
        foreach (var name in new[] { "own-1.txt.tmp", "notes.txt", "own-1.json", ".DS_Store" })
        {
            await File.WriteAllTextAsync(Path.Combine(folder, name), "PP1-0A00000000", Token);
        }

        Assert.Equal(["Mine"], await NamesAsync(s_orchard));
        Assert.Empty(_log.Lines);
    }

    [Fact]
    public async Task OnlyAPresetWithAnIdOfTheUsersOwnIsKept()
    {
        var preset = new OwnPreset("full-screen", s_orchard, TestPresets.Orchard);

        await Assert.ThrowsAsync<ArgumentException>(() => _store.SaveAsync(preset, Token));
        await Assert.ThrowsAsync<ArgumentException>(() => _store.SaveAsync(preset with { Id = "own-../../x" }, Token));
        await Assert.ThrowsAsync<ArgumentException>(
            () => _store.SaveAsync(preset with { Id = "own-1", Preset = preset.Preset with { Size = 0 } }, Token));
        await Assert.ThrowsAsync<ArgumentException>(() => _store.DeleteAsync("..", s_orchard, Token));
        await Assert.ThrowsAsync<ArgumentException>(() => _store.ShareAsync("full-screen", s_orchard, Token));
        Assert.Empty(Directory.GetFileSystemEntries(_folder.Path));
    }

    private async Task<OwnPreset> SaveAsync(TitleId? title, string name)
    {
        var preset = new OwnPreset(ControlPresetNames.NewOwn(), title, TestPresets.Orchard with { Name = name });
        await _store.SaveAsync(preset, Token);
        return preset;
    }

    private async Task<IEnumerable<string>> NamesAsync(TitleId? title) =>
        (await _store.ListAsync(title, Token)).Select(preset => preset.Preset.Name);
}
