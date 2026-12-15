// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.About;
using Paneport.Core.ViewModels;
using Xunit;

namespace Paneport.Core.Tests.About;

// S9.0.2: the version that the About section shows and where it links to.
public sealed class AppVersionTests
{
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";

    [Fact]
    public void AReleaseShowsItsVersionsAndLinksToItsReleasePage()
    {
        var version = new AppVersion("0.1.0", "123", Commit, "v0.1.0");

        Assert.Equal("0.1.0 (123)", version.Text);
        Assert.Equal("https://github.com/recelilious/Paneport/releases/tag/v0.1.0", version.SourceLink);
    }

    [Fact]
    public void ABuildThatNoReleaseMadeLinksToItsCommit()
    {
        Assert.Equal($"https://github.com/recelilious/Paneport/tree/{Commit}", new AppVersion("0.1.0", "439", Commit).SourceLink);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("Not recorded: a local build", null)]
    [InlineData("0123456789ABCDEF0123456789ABCDEF01234567", null)]
    [InlineData("0123456", "")]
    [InlineData(null, "v")]
    [InlineData(null, "0.1.0")]
    [InlineData(null, "v0.1.0/../../x")]
    [InlineData(null, "v0.1.0?x")]
    [InlineData(null, "v0.1.0+build")]
    public void AnythingElseLinksToTheRepository(string? commit, string? tag)
    {
        Assert.Equal("https://github.com/recelilious/Paneport", new AppVersion("0.1.0", "1", commit, tag).SourceLink);
    }

    [Fact]
    public void ABuildWithoutABuildNumberShowsTheVersionAlone()
    {
        Assert.Equal("Desktop build", new AppVersion("Desktop build", string.Empty).Text);
    }

    [Fact]
    public void ATextIsSplitIntoItsParagraphs()
    {
        Assert.Equal(
            ["Name\nMIT", "First line.\nSecond line.", "Last."],
            LicenseTextViewModel.Split("\n\nName\r\nMIT  \r\n\r\n \t\nFirst line.\nSecond line.\n\n\n\nLast.\n"));
        Assert.Empty(LicenseTextViewModel.Split(" \n\n"));
    }
}
