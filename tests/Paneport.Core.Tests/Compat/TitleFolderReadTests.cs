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

    private static TimeSpan Wait => TimeSpan.FromSeconds(10);

    public void Dispose() => _workspace.Dispose();

    // The race shows only on Windows, where the share mode of an open file is enforced: there a reader that did
    // not share write makes the write below throw. On Unix .NET's FileShare is advisory, so the write succeeds
    // either way and the test checks only that the read still gives the new entry.
    [Fact]
    public async Task TheBundledFileCanBeWrittenWhileAReadHoldsItAndTheReadThenGivesTheNewEntry()
    {
        _files.Bundled(Id, CegStatus.No);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var folder = new TitleFolder(_workspace.BundledFolder, CompatLayer.Bundled)
        {
            // Bounded and cancellable, so that a failing run ends in a report and not in a hang.
            WhileOpen = async token =>
            {
                entered.TrySetResult();
                await release.Task.WaitAsync(Wait, token);
            },
        };

        var reading = folder.LoadAsync(TitleId.Steam(Id), Token);
        try
        {
            await entered.Task.WaitAsync(Wait, Token);

            // The reader holds the file open. On Windows a reader that did not share write would make this
            // throw an IOException.
            _files.Bundled(Id, CegStatus.Unknown);
        }
        finally
        {
            // Whatever happened above, the held read is let go and its file closes.
            release.TrySetResult();
        }

        var result = await reading.WaitAsync(Wait, Token);

        Assert.Equal(TitleEntryStatus.Loaded, result.Status);
        Assert.Equal(CegStatus.Unknown, result.Entry!.Drm!.Ceg);
    }
}
