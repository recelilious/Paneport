// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.SteamLibraryPages;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// What the launch flow sees to before a title's own Windows files are deleted with it: no Windows
// session is there, and the file manager renames nothing.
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

        Assert.Null(await _games.Controller.DeleteWindowsFilesAsync(s_id, Token));

        Assert.True(File.Exists(save));
        Assert.False(_games.Controller.IsRemovingWindowsFiles(s_id));
    }

    [Fact]
    public async Task TheFilesGoOnceTheFileManagerRenamesNothing()
    {
        var save = _games.AddOwnFiles(s_id);
        var renaming = await _games.FileGate.EnterAsync(Token);

        var deletion = _games.Controller.DeleteWindowsFilesAsync(s_id, Token);

        // Known before the wait, so that no further renaming begins on the drive.
        Assert.True(_games.Controller.IsRemovingWindowsFiles(s_id));
        Assert.False(deletion.IsCompleted);
        Assert.True(File.Exists(save));

        renaming.Dispose();
        using (var removal = await deletion)
        {
            Assert.NotNull(removal);
            Assert.False(File.Exists(save));
            Assert.True(_games.Controller.IsRemovingWindowsFiles(s_id));
        }

        Assert.False(_games.Controller.IsRemovingWindowsFiles(s_id));
    }
}
