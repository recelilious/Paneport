// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;
using Xunit;

namespace Paneport.Core.Tests.Files;

// What reads the files for long, and a deletion of files that it could be reading.
public sealed class FileWorkGateTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task NothingIsKeptOutUntilTheLastWorkHasRead()
    {
        using var gate = new FileWorkGate();
        var copy = await gate.ReadAsync(Token);
        var export = await gate.ReadAsync(Token);

        copy.Dispose();
        copy.Dispose();
        Assert.True(gate.IsRead);
        Assert.Null(gate.TryKeepOut());

        export.Dispose();
        Assert.False(gate.IsRead);
        using var deletion = gate.TryKeepOut();
        Assert.NotNull(deletion);
    }

    [Fact]
    public async Task AWorkWaitsForTheLastOfTheDeletions()
    {
        using var gate = new FileWorkGate();
        var one = gate.TryKeepOut();
        var other = gate.TryKeepOut();
        var work = gate.ReadAsync(Token);

        one!.Dispose();
        Assert.False(work.IsCompleted);
        Assert.False(gate.IsRead);

        other!.Dispose();
        using (await work)
        {
            Assert.True(gate.IsRead);
        }

        Assert.False(gate.IsRead);
    }

    [Fact]
    public async Task AWorkThatIsCancelledWhileItWaitsReadsNothing()
    {
        using var gate = new FileWorkGate();
        using var cancel = new CancellationTokenSource();
        var deletion = gate.TryKeepOut();
        var work = gate.ReadAsync(cancel.Token);

        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work);
        deletion!.Dispose();
        Assert.False(gate.IsRead);
        using var next = gate.TryKeepOut();
        Assert.NotNull(next);
    }
}
