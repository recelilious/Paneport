// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Compat;

// A read of a title file while the app writes it (PR #164). The read is held after its file is open, so that
// the write comes in while the reader holds the file, on every run and at any speed.
public sealed class TitleFolderReadTests : IDisposable
{
    private const uint Id = SteamSamples.FirstId;

    private readonly ImportWorkspace _workspace = new();
    private readonly SteamCompatFiles _files;

    public TitleFolderReadTests()
    {
        _files = new SteamCompatFiles(_workspace);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task TheBundledFileCanBeWrittenWhileAReadHoldsItAndTheReadThenGivesTheNewEntry()
    {
        _files.Bundled(Id, CegStatus.No);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var folder = new TitleFolder(_workspace.BundledFolder, CompatLayer.Bundled)
        {
            WhileOpen = async _ =>
            {
                entered.TrySetResult();
                await release.Task;
            },
        };

        var reading = folder.LoadAsync(TitleId.Steam(Id), Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);

        // The reader holds the file open. A reader that did not share write would make this throw an IOException.
        _files.Bundled(Id, CegStatus.Unknown);

        release.SetResult();
        var result = await reading;

        Assert.Equal(TitleEntryStatus.Loaded, result.Status);
        Assert.Equal(CegStatus.Unknown, result.Entry!.Drm!.Ceg);
    }
}
