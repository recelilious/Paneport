// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;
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
