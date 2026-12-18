// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Xunit;

namespace Paneport.Core.Tests.Diagnostics;

// S10.2.6: the runtime line of Diagnostics and the gate summaries names the runtime and its
// version, and tells Mono from CoreCLR by the description that the runtime gives of itself; the
// compilation line of the iOS stamp follows the build configuration.
public sealed class RuntimeDescriptionTests
{
    [Fact]
    public void ADotNetDescriptionIsCoreClr()
    {
        Assert.Equal("CoreCLR 11.0.1", RuntimeDescription.From(".NET 11.0.1", new Version(11, 0, 1)));
    }

    [Fact]
    public void AMonoDescriptionIsMono()
    {
        Assert.Equal("Mono 10.0.14", RuntimeDescription.From("Mono 10.0.14", new Version(10, 0, 14)));
    }

    [Fact]
    public void OnlyADescriptionThatStartsWithMonoIsMono()
    {
        Assert.Equal("CoreCLR 11.0.1", RuntimeDescription.From("Not Mono, .NET 11.0.1", new Version(11, 0, 1)));
        Assert.Equal("CoreCLR 11.0.1", RuntimeDescription.From("mono 11.0.1", new Version(11, 0, 1)));
    }

    [Fact]
    public void ADescriptionAndAVersionAreRequired()
    {
        Assert.Throws<ArgumentNullException>(() => RuntimeDescription.From(null!, new Version(11, 0, 1)));
        Assert.Throws<ArgumentNullException>(() => RuntimeDescription.From(".NET 11.0.1", null!));
    }

    [Fact]
    public void TheCurrentRuntimeOfTheTestsIsCoreClrAtItsVersion()
    {
        // The tests run on CoreCLR, and Environment.Version holds the version of that runtime.
        Assert.Equal($"CoreCLR {Environment.Version}", RuntimeDescription.Current);
    }

    [Theory]
    [InlineData("Release")]
    [InlineData("release")]
    [InlineData("RELEASE")]
    public void AReleaseConfigurationIsCompositeReadyToRun(string configuration)
    {
        Assert.Equal("Composite ReadyToRun", RuntimeDescription.CompilationFor(configuration));
    }

    [Theory]
    [InlineData("Debug")]
    [InlineData("Not recorded")]
    [InlineData("")]
    [InlineData("Release ")]
    [InlineData(null)]
    public void AnyOtherConfigurationOrNoneIsPartialReadyToRun(string? configuration)
    {
        Assert.Equal("Partial ReadyToRun", RuntimeDescription.CompilationFor(configuration));
    }
}
