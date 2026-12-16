// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.About;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.About;

// S9.0.1: the notices read from the bundle's licenses folder, and never from outside it.
public sealed class FolderNoticeSourceTests : IDisposable
{
    private readonly TemporaryFolder _bundle = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Licenses => Path.Combine(_bundle.Path, "licenses");

    public void Dispose() => _bundle.Dispose();

    [Fact]
    public async Task AFileOfTheFolderIsRead()
    {
        Directory.CreateDirectory(Path.Combine(Licenses, "texts"));
        await File.WriteAllTextAsync(Path.Combine(Licenses, "index.json"), "{}", Token);
        await File.WriteAllTextAsync(Path.Combine(Licenses, "texts", "01-a.txt"), "The text.\n", Token);
        var source = new FolderNoticeSource(Licenses);

        Assert.Equal("{}", await source.ReadAsync("index.json", Token));
        Assert.Equal("The text.\n", await source.ReadAsync("texts/01-a.txt", Token));
    }

    [Fact]
    public async Task AMissingFileOrFolderReadsAsMissing()
    {
        var source = new FolderNoticeSource(Licenses);

        Assert.Null(await source.ReadAsync("index.json", Token));
        Directory.CreateDirectory(Licenses);
        Assert.Null(await source.ReadAsync("texts/01-a.txt", Token));
        Assert.Null(await source.ReadAsync("texts", Token));
    }

    [Fact]
    public async Task AFileLongerThanTheLimitReadsAsMissing()
    {
        Directory.CreateDirectory(Licenses);
        await using (var file = File.Create(Path.Combine(Licenses, "index.json")))
        {
            file.SetLength(FolderNoticeSource.MaxLength + 1);
        }

        Assert.Null(await new FolderNoticeSource(Licenses).ReadAsync("index.json", Token));
    }

    [Theory]
    [InlineData("../Info.plist")]
    [InlineData("texts/../../Info.plist")]
    [InlineData("..\\Info.plist")]
    [InlineData("")]
    public async Task APathOutsideTheFolderReadsAsMissingThoughTheFileExists(string path)
    {
        Directory.CreateDirectory(Path.Combine(Licenses, "texts"));
        await File.WriteAllTextAsync(Path.Combine(_bundle.Path, "Info.plist"), "outside", Token);
        var source = new FolderNoticeSource(Licenses);

        Assert.Null(await source.ReadAsync(path, Token));
        Assert.Null(await source.ReadAsync(Path.Combine(_bundle.Path, "Info.plist"), Token));
    }
}
