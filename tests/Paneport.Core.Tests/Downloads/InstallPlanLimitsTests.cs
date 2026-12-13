// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Downloads;
using Paneport.Tests.Fakes;
using Xunit;
using static Paneport.Core.Tests.Downloads.DownloadTestSupport;

namespace Paneport.Core.Tests.Downloads;

// S7.1.2 and S7.1.3: what the plan refuses before a file is created (section 9 and section 10):
// names that APFS would take for one file, paths that the device cannot open and chunks whose
// lengths ask for too much memory.
public sealed class InstallPlanLimitsTests
{
    // "e" with an acute accent, as one character and as a letter with a combining mark.
    private static readonly string s_composed = "caf" + (char)0x00E9 + ".txt";
    private static readonly string s_decomposed = "cafe" + (char)0x0301 + ".txt";

    [Fact]
    public void TwoNamesThatDifferOnlyInUnicodeFormAreOneFile()
    {
        var depot = new SyntheticDepot()
            .AddFile(s_composed, 10, seed: 1)
            .AddFile(s_decomposed, 20, seed: 2);

        var plan = PlanOf(depot);

        var file = Assert.Single(plan.Files);
        Assert.Equal(20, file.Size);
        Assert.Equal(s_composed, file.Path);
    }

    [Fact]
    public void FoldersThatDifferOnlyInUnicodeFormAreOneFolderAndTheFilesInThemShareIt()
    {
        var depot = new SyntheticDepot()
            .AddFile(s_composed + "\\a.bin", 10, seed: 1)
            .AddFile(s_decomposed + "\\b.bin", 10, seed: 2);

        var plan = PlanOf(depot);

        Assert.Equal([s_composed], plan.Folders);
        Assert.Equal([s_composed + "/a.bin", s_composed + "/b.bin"], plan.Files.Select(static f => f.Path));
    }

    [Fact]
    public void AFileAndAFolderThatDifferOnlyInUnicodeFormConflict()
    {
        var depot = new SyntheticDepot()
            .AddFile(s_composed, 10, seed: 1)
            .AddFile(s_decomposed + "\\x.bin", 10, seed: 2);

        var exception = Assert.Throws<DownloadRefusedException>(() => PlanOf(depot));

        Assert.Equal(DownloadRefusal.PathConflict, exception.Reason);
    }

    [Fact]
    public void AnUpdateTakesTheSpellingOfTheInstalledFileWhateverItsUnicodeForm()
    {
        var old = new SyntheticDepot(manifestId: 1).AddFile(s_composed, 10, seed: 1);
        var current = new SyntheticDepot(manifestId: 2).AddFile(s_decomposed, 12, seed: 2);

        var plan = InstallPlan.Create([current.Manifest()], InstalledAt("none", old));

        Assert.Equal(s_composed, Assert.Single(plan.Files).Path);
        Assert.Empty(plan.Deletions.Files);
    }

    [Fact]
    public void TextThatCannotBeNormalizedIsRefusedAsAnUnsafePath()
    {
        var table = new PathTable(null);

        var exception = Assert.Throws<DownloadRefusedException>(() => table.AddFile("a" + (char)0xD800 + "b", out _));

        Assert.Equal(DownloadRefusal.UnsafePath, exception.Reason);
        Assert.Throws<DownloadRefusedException>(() => table.Find(("a" + (char)0xDC00).AsSpan()));
    }

    [Fact]
    public void APathThatPassesTheLimitWithTheRootIsRefusedAndOneThatReachesItIsNot()
    {
        const int Root = 100;
        var fits = PathOfBytes(InstallPlan.MaxFullPathBytes - Root - 1, 'a');
        var tooLong = PathOfBytes(InstallPlan.MaxFullPathBytes - Root, 'a');

        var plan = InstallPlan.Create([Raw(fits)], null, Root);
        var exception = Assert.Throws<DownloadRefusedException>(() => InstallPlan.Create([Raw(tooLong)], null, Root));

        Assert.Single(plan.Files);
        Assert.Equal(DownloadRefusal.PathTooLong, exception.Reason);
        Assert.Single(InstallPlan.Create([Raw(tooLong)], null, 0).Files);
    }

    [Fact]
    public void ThePathLimitCountsBytesOfUtf8AndNotCharacters()
    {
        // Three bytes for each character: 300 characters and a little more than 900 bytes.
        var name = PathOfBytes(903, (char)0x20AC);
        var bytes = Encoding.UTF8.GetByteCount(name);
        var manifest = Raw(name);

        Assert.Single(InstallPlan.Create([manifest], null, InstallPlan.MaxFullPathBytes - bytes - 1).Files);
        Assert.Equal(
            DownloadRefusal.PathTooLong,
            Assert.Throws<DownloadRefusedException>(() => InstallPlan.Create([manifest], null, InstallPlan.MaxFullPathBytes - bytes)).Reason);
    }

    [Fact]
    public void AChunkWhoseCompressedLengthIsTooLargeIsRefusedButOneOfTheLimitIsNot()
    {
        var id = new byte[ManifestChunk.IdLength];
        ManifestChunk chunkOf(uint compressed) => new(id, 0, 0, compressed, 100);

        var fits = PlanOfRaw(new ManifestFile("a", 100, isDirectory: false, [chunkOf(InstallPlan.MaxCompressedLength)]));
        var exception = Assert.Throws<DownloadRefusedException>(
            () => PlanOfRaw(new ManifestFile("b", 100, isDirectory: false, [chunkOf(InstallPlan.MaxCompressedLength + 1)])));

        Assert.Single(fits.Chunks);
        Assert.Equal(DownloadRefusal.ChunkTooLarge, exception.Reason);
        Assert.Throws<DownloadRefusedException>(
            () => PlanOfRaw(new ManifestFile("c", 100, isDirectory: false, [chunkOf(int.MaxValue)])));
    }

    [Fact]
    public void AChunkWithContentAndNoCompressedLengthIsRefused()
    {
        var id = new byte[ManifestChunk.IdLength];

        var exception = Assert.Throws<DownloadRefusedException>(
            () => PlanOfRaw(new ManifestFile("a", 100, isDirectory: false, [new ManifestChunk(id, 0, 0, 0, 100)])));

        Assert.Equal(DownloadRefusal.BadChunkLayout, exception.Reason);
    }

    // A path of this many bytes in UTF-8 made of parts that are short enough to be allowed. The
    // character may take up to three bytes, so the length is a multiple of its size.
    private static string PathOfBytes(int bytes, char character)
    {
        var size = Encoding.UTF8.GetByteCount([character]);
        var builder = new StringBuilder();
        while (Encoding.UTF8.GetByteCount(builder.ToString()) + (80 * size) < bytes)
        {
            builder.Append(character, 50).Append('/');
        }

        var left = (bytes - Encoding.UTF8.GetByteCount(builder.ToString())) / size;
        return builder.Append(character, Math.Max(left, 1)).ToString();
    }

    private static DepotManifestData Raw(string name) =>
        new SyntheticDepot().AddRaw(RawFile(name, 10, RawChunk(0, 10))).Manifest();
}
