// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;

namespace Paneport.Core.Tests.Downloads;

// S7.1.6: an update copies a chunk from the installed files only after its hash was checked
// (section 11).
public sealed class InstalledContentTests
{
    private static readonly byte[] s_kept = SyntheticDepot.Bytes(600, 1);

    private static (InstallPlan Plan, InstalledContent Content, SyntheticDepot Old) Setup(TemporaryFolder folder, params SyntheticDepot[] oldDepots)
    {
        var old = oldDepots.Length > 0
            ? oldDepots[0]
            : new SyntheticDepot(manifestId: 1).AddPieces("bin\\old.bin", s_kept, SyntheticDepot.Bytes(400, 2));
        foreach (var depot in oldDepots.Length > 0 ? oldDepots : [old])
        {
            depot.WriteTo(folder.Path);
        }

        var current = new SyntheticDepot(manifestId: 2).AddPieces("new.bin", SyntheticDepot.Bytes(50, 3), s_kept);
        var plan = UpdatePlan(folder.Path, [old], current);
        return (plan, new InstalledContent(plan, folder.Path), old);
    }

    [Fact]
    public void AChunkThatAnInstalledFileHasIsReadAndVerified()
    {
        using var folder = new TemporaryFolder();
        var (plan, content, _) = Setup(folder);

        Assert.True(content.TryReadChunk(plan.Chunks.Single(c => c.Length == 600), out var bytes));
        Assert.Equal(s_kept, bytes);
    }

    [Fact]
    public void AChunkNoInstalledFileHasIsNotReturned()
    {
        using var folder = new TemporaryFolder();
        var (plan, content, _) = Setup(folder);

        Assert.False(content.TryReadChunk(plan.Chunks.Single(c => c.Length == 50), out var bytes));
        Assert.Null(bytes);
    }

    [Fact]
    public void AChunkWhoseInstalledBytesChangedIsNotReturned()
    {
        using var folder = new TemporaryFolder();
        var (plan, content, _) = Setup(folder);
        var path = folder.FileOf("bin/old.bin");
        var bytes = File.ReadAllBytes(path);
        bytes[100] ^= 1;
        File.WriteAllBytes(path, bytes);

        Assert.False(content.TryReadChunk(plan.Chunks.Single(c => c.Length == 600), out _));
    }

    [Fact]
    public void AFileThatVanishedAfterThePlanIsNotAnError()
    {
        using var folder = new TemporaryFolder();
        var (plan, content, _) = Setup(folder);
        File.Delete(folder.FileOf("bin/old.bin"));

        Assert.False(content.TryReadChunk(plan.Chunks.Single(c => c.Length == 600), out _));
    }

    [Fact]
    public void AnotherPlaceIsTriedWhenTheFirstIsDamaged()
    {
        using var folder = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1)
            .AddPieces("a.bin", s_kept)
            .AddPieces("b.bin", s_kept);
        var (plan, content, _) = Setup(folder, old);
        File.WriteAllBytes(folder.FileOf("a.bin"), new byte[600]);

        Assert.True(content.TryReadChunk(plan.Chunks.Single(c => c.Length == 600), out var bytes));
        Assert.Equal(s_kept, bytes);
    }

    [Fact]
    public void AChunkBehindALinkedFolderIsNotRead()
    {
        using var folder = new TemporaryFolder();
        using var outside = new TemporaryFolder();
        var old = new SyntheticDepot(manifestId: 1).AddPieces("bin\\old.bin", s_kept);
        var (plan, content, _) = Setup(folder, old);
        Directory.Move(folder.FileOf("bin"), outside.FileOf("bin"));
        if (!LinkSupport.TryCreateFolderLink(folder.FileOf("bin"), outside.FileOf("bin")))
        {
            Assert.Skip("This system does not let the test create links.");
        }

        Assert.False(content.TryReadChunk(plan.Chunks.Single(c => c.Length == 600), out _));
    }
}
