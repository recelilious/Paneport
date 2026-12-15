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
    public void ABuildOfTheIosJobLinksToItsRun()
    {
        var version = new AppVersion("0.1.0", "439", Commit, "Not recorded", "https://github.com/recelilious/Paneport/actions/runs/49514158747");

        Assert.Equal(SourceKind.Run, version.Source);
        Assert.Equal("https://github.com/recelilious/Paneport/actions/runs/49514158747", version.SourceLink);
        Assert.Equal(SourceKind.Release, (version with { ReleaseTag = "v0.1.0" }).Source);
    }

    [Fact]
    public void ABuildThatNeitherMadeLinksToItsCommit()
    {
        var version = new AppVersion("0.1.0", "439", Commit, "Not recorded", "Not recorded");

        Assert.Equal(SourceKind.Repository, version.Source);
        Assert.Equal($"https://github.com/recelilious/Paneport/tree/{Commit}", version.SourceLink);
    }

    [Theory]
    [InlineData("https://github.com/recelilious/Paneport/actions/runs/")]
    [InlineData("https://github.com/recelilious/Paneport/actions/runs/12a")]
    [InlineData("https://github.com/recelilious/Paneport/actions/runs/12/attempts/2")]
    [InlineData("https://github.com/someone-else/Paneport/actions/runs/12")]
    [InlineData("http://github.com/recelilious/Paneport/actions/runs/12")]
    [InlineData("https://github.com/recelilious/Paneport/actions/runs/123456789012345678901")]
    public void APageThatIsNotARunOfTheRepositoryIsNotLinked(string url)
    {
        Assert.Equal(SourceKind.Repository, new AppVersion("0.1.0", "1", RunUrl: url).Source);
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
        Assert.Equal("unknown", AppVersion.Unknown.Text);
    }

    [Fact]
    public async Task PaneportsOwnLicenseIsTheMitText()
    {
        var license = new PaneportLicense();

        var text = await license.ReadAsync(PaneportLicense.Component.Text, TestContext.Current.CancellationToken);

        Assert.NotNull(text);
        Assert.StartsWith("MIT License", text, StringComparison.Ordinal);
        Assert.Contains("Copyright (c) 2026 recelilious and the Paneport contributors", text, StringComparison.Ordinal);
        Assert.Null(await license.ReadAsync("index.json", TestContext.Current.CancellationToken));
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
