// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Prefixes;
using Paneport.Core.Storage;
using Xunit;

namespace Paneport.Core.Tests.Library;

/// <summary>
/// The Windows files of an added program that is removed and comes back. Its saves in them stay, so it has to find
/// them again (C-0008 section 5; <c>docs/design/compat-db.md</c> section 4).
/// </summary>
public sealed class RemovedProgramTests : IDisposable
{
    private readonly ImportWorkspace _workspace = new();
    private readonly FileLastUsedStore _uses;
    private readonly GameImporter _importer;

    public RemovedProgramTests()
    {
        _uses = Uses();
        _importer = Importer(_uses);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _importer.Dispose();
        _uses.Dispose();
        _workspace.Dispose();
    }

    [Theory]
    [InlineData(PrefixMode.Shared, PrefixMode.Isolated)]
    [InlineData(PrefixMode.Isolated, PrefixMode.Shared)]
    public async Task AProgramThatComesBackRunsWhereItsSavesAre(PrefixMode ranIn, PrefixMode userDefault)
    {
        var id = await AddAsync(_importer);
        await _workspace.Device.UpdateAsync(id, entry => entry! with { Prefix = ranIn }, Token);
        if (ranIn == PrefixMode.Isolated)
        {
            AddOwnFiles(id);
        }

        await _importer.RemoveAsync(id, Token);
        Assert.Equal(TitleEntryStatus.Missing, (await _workspace.Device.LoadAsync(id, Token)).Status);
        _workspace.UserDefaults.Saved = new() { Prefix = userDefault };

        // The next run of the app has only the file.
        using var uses = Uses();
        using var importer = Importer(uses);
        Assert.Equal(id, await AddAsync(importer));

        Assert.Equal(ranIn, (await _workspace.Compat.LoadAsync(id, Token)).Effective.Prefix);
        Assert.Null(uses.Snapshot[id].Prefix);
    }

    // Removed with its Windows files, a program leaves nothing that a later import would find.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AProgramComesBackWithItsOldFilesOnlyWhereTheyStayed(bool filesGoToo)
    {
        var id = await AddAsync(_importer);
        var save = AddOwnFiles(id);
        await _workspace.Device.UpdateAsync(id, entry => entry! with { Prefix = PrefixMode.Isolated }, Token);
        await _uses.PlayedAsync(id);
        using var installer = Installer();

        await (filesGoToo
            ? _importer.RemoveWithWindowsFilesAsync(
                id,
                token => installer.DeleteOwnAsync(id, static () => false, token),
                Token)
            : _importer.RemoveAsync(id, Token));

        Assert.Equal(TitleEntryStatus.Missing, (await _workspace.Device.LoadAsync(id, Token)).Status);
        _workspace.UserDefaults.Saved = new() { Prefix = PrefixMode.Shared };
        using var uses = Uses();
        using var importer = Importer(uses);
        await AddAsync(importer);

        Assert.Equal(!filesGoToo, File.Exists(save));
        Assert.Equal(
            filesGoToo ? PrefixMode.Shared : PrefixMode.Isolated,
            (await _workspace.Compat.LoadAsync(id, Token)).Effective.Prefix);
        Assert.Equal(
            filesGoToo ? null : PrefixMode.Isolated,
            (await _workspace.Device.LoadAsync(id, Token)).Entry!.Prefix);

        // Without a time of use, nothing later takes it for a program that was played in the shared
        // files.
        Assert.Null(uses.Snapshot[id].Played);
        Assert.Null(uses.Snapshot[id].Prefix);
    }

    // The first removal stopped after the Windows files had gone, so the second one asks about none.
    [Fact]
    public async Task AProgramWhoseWindowsFilesWentBeforeItComesBackLikeANewOne()
    {
        var id = await AddAsync(_importer);
        var save = AddOwnFiles(id);
        await _workspace.Device.UpdateAsync(id, entry => entry! with { Prefix = PrefixMode.Isolated }, Token);
        await _uses.PlayedAsync(id);
        using var installer = Installer();
        Assert.True(await installer.DeleteOwnAsync(id, static () => false, Token));

        await _importer.RemoveAsync(id, Token);

        Assert.False(File.Exists(save));
        _workspace.UserDefaults.Saved = new() { Prefix = PrefixMode.Shared };
        using var uses = Uses();
        using var importer = Importer(uses);
        await AddAsync(importer);
        Assert.Equal(PrefixMode.Shared, (await _workspace.Compat.LoadAsync(id, Token)).Effective.Prefix);
        Assert.Null(uses.Snapshot[id].Prefix);
    }

    [Fact]
    public async Task AProgramWhoseWindowsFilesCannotGoStaysAsItIs()
    {
        var id = await AddAsync(_importer);
        await _uses.PlayedAsync(id);
        var played = _uses.Snapshot[id];
        var during = false;

        await Assert.ThrowsAsync<ImportException>(() => _importer.RemoveWithWindowsFilesAsync(
            id,
            _ =>
            {
                during = _importer.IsRemoving(id);
                return Task.FromResult(false);
            },
            Token));

        Assert.True(during);
        Assert.False(_importer.IsRemoving(id));
        Assert.True(Directory.Exists(_importer.InstallFolderOf(id)));
        Assert.Equal(TitleEntryStatus.Loaded, (await _workspace.Device.LoadAsync(id, Token)).Status);
        Assert.Equal(played, _uses.Snapshot[id]);
    }

    // The file manager changes nothing in its folder meanwhile (C-0004 section 4).
    [Fact]
    public async Task TheImporterSaysWhichProgramItRemovesUntilThatIsDone()
    {
        var id = await AddAsync(_importer);
        await _uses.PlayedAsync(id);
        var during = new List<bool>();
        _uses.Changed += (_, _) => during.Add(_importer.IsRemoving(id));
        Assert.False(_importer.IsRemoving(id));

        await _importer.RemoveAsync(id, Token);

        Assert.Equal([true], during.Distinct());
        Assert.False(_importer.IsRemoving(id));
    }

    [Fact]
    public async Task AProgramThatNeverRanLeavesNothingAndFollowsTheDefault()
    {
        var id = await AddAsync(_importer);

        await _importer.RemoveAsync(id, Token);
        Assert.Empty(_uses.Snapshot);
        _workspace.UserDefaults.Saved = new() { Prefix = PrefixMode.Isolated };
        await AddAsync(_importer);

        Assert.Null((await _workspace.Device.LoadAsync(id, Token)).Entry!.Prefix);
        Assert.Equal(PrefixMode.Isolated, (await _workspace.Compat.LoadAsync(id, Token)).Effective.Prefix);
    }

    // The app itself tells the player to remove such a title and to import it again. Its entry says nothing then, and
    // of a program whose start could not be noted it says nothing either.
    [Theory]
    [InlineData(true, false, PrefixMode.Shared)]
    [InlineData(true, true, PrefixMode.Isolated)]
    [InlineData(false, false, PrefixMode.Shared)]
    [InlineData(false, true, PrefixMode.Isolated)]
    public async Task WhereTheEntrySaysNothingTheFolderAndTheTimesDo(bool isDamaged, bool hasOwnFiles, PrefixMode ranIn)
    {
        var id = await AddAsync(_importer);
        if (hasOwnFiles)
        {
            Directory.CreateDirectory(Path.Combine(_workspace.Storage.PathOf(StorageLayout.Prefixes), id.ToString()));
        }

        if (isDamaged)
        {
            await File.WriteAllTextAsync(
                Path.Combine(_workspace.Storage.PathOf(StorageLayout.Compat), $"{id}.json"), "not an entry", Token);
        }
        else
        {
            await _uses.PlayedAsync(id);
        }

        await _importer.RemoveAsync(id, Token);
        _workspace.UserDefaults.Saved = new() { Prefix = hasOwnFiles ? PrefixMode.Shared : PrefixMode.Isolated };
        await AddAsync(_importer);

        Assert.Equal(ranIn, (await _workspace.Compat.LoadAsync(id, Token)).Effective.Prefix);
    }

    // As after a removal by an older build, which kept nothing.
    [Fact]
    public async Task AProgramWhoseOwnWindowsFilesAreThereRunsInThem()
    {
        Directory.CreateDirectory(Path.Combine(_workspace.Storage.PathOf(StorageLayout.Prefixes), "local-orchard"));

        var id = await AddAsync(_importer);

        Assert.Equal(PrefixMode.Isolated, (await _workspace.Compat.LoadAsync(id, Token)).Effective.Prefix);
    }

    private string AddOwnFiles(TitleId id)
    {
        var folder = Path.Combine(_workspace.Storage.PathOf(StorageLayout.Prefixes), id.ToString(), "drive_c");
        Directory.CreateDirectory(folder);
        var save = Path.Combine(folder, "slot.sav");
        File.WriteAllText(save, "a save");
        return save;
    }

    private PrefixInstaller Installer() => new(
        _workspace.Root, Path.Combine(_workspace.Root, "no-template"), new PhysicalPrefixFiles(), _workspace.Marks, _workspace.Log);

    private FileLastUsedStore Uses() => new(
        _workspace.Storage.PathOf(StorageLayout.Settings), new PhysicalFileSystem(), TimeProvider.System, _workspace.Log);

    private GameImporter Importer(FileLastUsedStore uses) => new(
        _workspace.Root, _workspace.Storage, _workspace.Compat, _ => _workspace.FreeBytes, _workspace.Log, lastUsed: uses);

    private async Task<TitleId> AddAsync(GameImporter importer)
    {
        var candidate = await importer.InspectAsync(_workspace.InImport("Orchard", "clean"), Token);
        return await importer.ImportAsync(candidate, SyntheticFolder.MainProgram, "Orchard", null, Token);
    }
}
