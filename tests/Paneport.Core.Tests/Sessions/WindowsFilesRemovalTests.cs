// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;
using Paneport.Core.Tests.SteamLibraryPages;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// What the launch flow sees to before a title's own Windows files are deleted with it: no Windows
// session is there, the file manager renames nothing, and nothing reads the files.
public sealed class WindowsFilesRemovalTests : IDisposable
{
    private static readonly TitleId s_id = TitleId.Local("orchard");

    private readonly SteamGameFixture _games = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _games.Dispose();

    [Theory]
    [InlineData(SessionUser.Console)]
    [InlineData(SessionUser.FirstTry)]
    public async Task NothingGoesWhileAWindowsSessionIsThere(SessionUser holder)
    {
        var save = _games.AddOwnFiles(s_id);
        _games.Controller.LaunchSession.TryHold(holder);

        Assert.False(await DeleteAsync());

        Assert.True(File.Exists(save));
    }

    [Fact]
    public async Task ASessionThatComesBeforeTheFilesAreSetAsideKeepsThem()
    {
        var save = _games.AddOwnFiles(s_id);
        _games.Prefixes.DeletionGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var deletion = DeleteAsync();
        Assert.False(deletion.IsCompleted);

        // It came after the first look, and the installer asks once more.
        _games.Controller.LaunchSession.TryHold(SessionUser.Console);
        _games.Prefixes.DeletionGate.SetResult();

        Assert.False(await deletion);
        Assert.True(File.Exists(save));
    }

    [Fact]
    public async Task TheFilesGoOnceTheFileManagerRenamesNothing()
    {
        var save = _games.AddOwnFiles(s_id);
        var renaming = await _games.FileGate.EnterAsync(Token);

        var deletion = DeleteAsync();

        Assert.False(deletion.IsCompleted);
        Assert.True(File.Exists(save));

        renaming.Dispose();
        Assert.True(await deletion);
        Assert.False(File.Exists(save));
    }

    [Fact]
    public async Task FilesThatAreBeingReadStayAndWhatComesDuringTheDeletionWaits()
    {
        var save = _games.AddOwnFiles(s_id);
        using (await _games.FileGate.ReadAsync(Token))
        {
            Assert.False(_games.Controller.TryKeepReadersOut(out _));
            Assert.False(await DeleteAsync());
        }

        Assert.True(File.Exists(save));
        Assert.True(_games.Controller.TryKeepReadersOut(out var alone));
        alone!.Dispose();
        _games.Prefixes.DeletionGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var deletion = DeleteAsync();
        var copy = _games.FileGate.ReadAsync(Token);
        Assert.False(copy.IsCompleted);

        _games.Prefixes.DeletionGate.SetResult();
        Assert.True(await deletion);
        Assert.False(File.Exists(save));
        (await copy).Dispose();
    }

    // The note has to be there first: without it a later look would move the title to the shared files.
    [Fact]
    public async Task FilesWhoseTitleCannotBeNotedStay()
    {
        var id = TitleId.Steam(620);
        var save = _games.AddOwnFiles(id);
        var entries = _games.Workspace.Storage.PathOf(StorageLayout.Compat);
        if (Directory.Exists(entries))
        {
            Directory.Delete(entries, recursive: true);
        }

        await File.WriteAllTextAsync(entries, "no folder", Token);

        using (_games.Controller.BeginRemovalWithFiles(id))
        {
            Assert.False(await _games.Controller.DeleteWindowsFilesAsync(id, Token));
        }

        Assert.True(File.Exists(save));
    }

    [Fact]
    public async Task ATitleIsKnownAsRemovedFromTheBeginningToTheEnd()
    {
        var controller = _games.Controller;
        var seen = new List<int>();
        controller.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(GameSessionController.RemovalsWithFiles))
            {
                seen.Add(controller.RemovalsWithFiles);
            }
        };
        await Assert.ThrowsAsync<InvalidOperationException>(() => controller.DeleteWindowsFilesAsync(s_id, Token));

        var removal = controller.BeginRemovalWithFiles(s_id);

        Assert.True(controller.IsRemovingWindowsFiles(s_id));
        Assert.False(controller.IsRemovingWindowsFiles(TitleId.Local("lantern")));
        Assert.Null(controller.BeginRemovalWithFiles(s_id));

        removal!.Dispose();
        removal.Dispose();
        Assert.False(controller.IsRemovingWindowsFiles(s_id));
        Assert.Equal([1, 0], seen);
    }

    // An added program's entry says so too, in case its removal stops before the program has gone.
    [Fact]
    public async Task TheEntrySaysWhichFilesWereTheTitlesOwn()
    {
        _games.AddOwnFiles(s_id);
        await _games.Workspace.Device.SaveAsync(
            new TitleEntry { Id = new TitleEntryId { Slug = "orchard", ExeSha256 = [new string('0', 64)] } }, Token);

        Assert.True(await DeleteAsync());

        Assert.Equal(PrefixMode.Isolated, (await _games.Workspace.Device.LoadAsync(s_id, Token)).Entry!.Prefix);
    }

    // As a page does it: the removal is known before the files go, until the title has gone or stays.
    private async Task<bool> DeleteAsync()
    {
        using var removal = _games.Controller.BeginRemovalWithFiles(s_id);
        return await _games.Controller.DeleteWindowsFilesAsync(s_id, Token);
    }
}
