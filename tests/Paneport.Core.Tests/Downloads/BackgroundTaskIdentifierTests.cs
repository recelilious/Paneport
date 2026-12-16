// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Xunit;

namespace Paneport.Core.Tests.Downloads;

// S7.1.4: the identifier of the background task for the bundle identifier that the app is installed
// with, and whether Info.plist permits it.
public sealed class BackgroundTaskIdentifierTests
{
    private const string Own = "io.github.recelilious.paneport";

    [Theory]
    [InlineData(Own, Own + ".download")]
    [InlineData(Own + ".EXAMPLE123", Own + ".EXAMPLE123.download")]
    public void TheWildcardCoversTheOwnAndAnExtendedBundleIdentifier(string installed, string identifier) =>
        Assert.Equal(identifier, BackgroundTaskIdentifier.ForApp(installed, [Own + ".*"]));

    [Fact]
    public void AnEntryWithoutAWildcardCoversOnlyItself()
    {
        Assert.Equal(Own + ".download", BackgroundTaskIdentifier.ForApp(Own, ["other", Own + ".download"]));
        Assert.Null(BackgroundTaskIdentifier.ForApp(Own + ".EXAMPLE123", [Own + ".download"]));
    }

    [Theory]
    [InlineData("com.example.other", Own + ".*")]
    [InlineData(Own + "x", Own + ".*")]
    [InlineData(Own, ".*")]
    [InlineData(Own, "*")]
    [InlineData(Own, "")]
    [InlineData(Own, Own + ".download.*")]
    [InlineData("IO.github.recelilious.paneport", Own + ".*")]
    [InlineData("", Own + ".*")]
    [InlineData(null, Own + ".*")]
    public void AnIdentifierThatNoEntryCoversIsRefused(string? installed, string entry) =>
        Assert.Null(BackgroundTaskIdentifier.ForApp(installed, [entry]));

    [Fact]
    public void WithoutEntriesNothingIsPermitted() => Assert.Null(BackgroundTaskIdentifier.ForApp(Own, []));
}
