// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Dock;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// S8.0.1: every row of the tables of docs/design/dock-host.md section 6.
public sealed class DockTextsTests
{
    private const string Fault = "Paneport could not start Steam's part of this game. This is a fault in Paneport.";
    private const string Unsupported =
        "This version of Paneport does not support the Steam files on this iPhone. An update of Paneport may be needed.";

    [Theory]
    [InlineData(64, Fault)]
    [InlineData(65, Fault)]
    [InlineData(66, "Steam's files are damaged. Paneport will restore them when you start the game again.")]
    [InlineData(67, Unsupported)]
    [InlineData(68, "Steam's files could not be loaded.")]
    [InlineData(69, Unsupported)]
    [InlineData(70, "Steam did not accept the saved sign-in. Sign out and sign in again. If this happens again, this game cannot start yet.")]
    [InlineData(71, "Steam did not answer. Check your connection.")]
    [InlineData(72, "Steam says that this account cannot play this game.")]
    [InlineData(73, "Steam says that this account is playing somewhere else. Close that game first, or wait a few minutes.")]
    [InlineData(74, "Steam could not prepare this game for this device.")]
    [InlineData(75, "Steam could not start this game.")]
    [InlineData(76, "Steam could not start this game.")]
    [InlineData(77, Fault)]
    [InlineData(78, "Steam's files could not be loaded.")]
    [InlineData(79, "Steam did not answer. Check your connection.")]
    [InlineData(80, "Steam could not prepare this game for this device.")]
    [InlineData(0, "Steam's part of this game stopped unexpectedly (exit code 0).")]
    [InlineData(1, "Steam's part of this game stopped unexpectedly (exit code 1).")]
    [InlineData(63, "Steam's part of this game stopped unexpectedly (exit code 63).")]
    [InlineData(81, "Steam's part of this game stopped unexpectedly (exit code 81).")]
    [InlineData(0xC0000005, "Steam's part of this game stopped unexpectedly (exit code 0xC0000005).")]
    [InlineData(-1073741819, "Steam's part of this game stopped unexpectedly (exit code 0xC0000005).")]
    public void EachExitCodeHasItsMessage(long code, string expected) => Assert.Equal(expected, DockTexts.DescribeExit(code));

    // The numbers are the interface to the C program, which holds the same ones.
    [Fact]
    public void TheCodesAreTheOnesOfTheTableAndHaveNoGap()
    {
        Assert.Equal(
            [
                DockExitCode.None,
                DockExitCode.Arguments,
                DockExitCode.NoToken,
                DockExitCode.ClientMissing,
                DockExitCode.ClientUnknown,
                DockExitCode.ClientLoad,
                DockExitCode.ClientInterface,
                DockExitCode.SignIn,
                DockExitCode.SignInTimeout,
                DockExitCode.NoLicense,
                DockExitCode.InUse,
                DockExitCode.Prepare,
                DockExitCode.Launch,
                DockExitCode.LaunchTimeout,
                DockExitCode.Internal,
                DockExitCode.ClientLoadTimeout,
                DockExitCode.LicenseTimeout,
                DockExitCode.PrepareTimeout,
            ],
            Enum.GetValues<DockExitCode>());
        Assert.Equal([0, .. Enumerable.Range(64, 17)], Enum.GetValues<DockExitCode>().Select(code => (int)code));
    }

    [Theory]
    [InlineData(ClientPackageRefusal.NoSupportedBuild, nameof(DockTexts.NoSupportedBuild))]
    [InlineData(ClientPackageRefusal.UnknownBuild, nameof(DockTexts.NoSupportedBuild))]
    [InlineData(ClientPackageRefusal.UnknownFile, nameof(DockTexts.NoSupportedBuild))]
    [InlineData(ClientPackageRefusal.SizeMismatch, nameof(DockTexts.PackagesNotSupported))]
    [InlineData(ClientPackageRefusal.HashMismatch, nameof(DockTexts.PackagesNotSupported))]
    [InlineData(ClientPackageRefusal.NotServed, nameof(DockTexts.NoLongerServed))]
    [InlineData(ClientPackageRefusal.TransferFailed, nameof(DockTexts.DownloadFailed))]
    public void EachPackageRefusalHasItsMessage(ClientPackageRefusal refusal, string expected)
    {
        expected = EnglishTexts.Text(typeof(DockTexts), expected);
        Assert.Equal(expected, DockTexts.Describe(refusal));
    }

    [Fact]
    public void EveryPackageRefusalIsCoveredByATest() => Assert.Equal(
        ["NoSupportedBuild", "UnknownBuild", "UnknownFile", "SizeMismatch", "HashMismatch", "TransferFailed", "NotServed"],
        Enum.GetNames<ClientPackageRefusal>());

    // The refusals of the design's last table, word for word.
    [Fact]
    public void TheRefusalsBeforeASessionReadAsTheDesignSays()
    {
        Assert.Equal(
            "This is a 32-bit game that needs Steam. Paneport cannot run these yet.",
            new DockReadiness(DockRefusal.ThirtyBitSteam).Text);
        Assert.Equal("Paneport cannot start 32-bit games through Steam yet.", new DockReadiness(DockRefusal.ThirtyBit).Text);
        Assert.Equal("Sign in to Steam to play this game.", new DockReadiness(DockRefusal.NotSignedIn).Text);
        Assert.Equal(
            "This game needs Steam's own software to run, and this version of Paneport does not support it yet.",
            DockReadiness.NotSupported.Text);
        Assert.Equal(
            "This game needs Steam's own software. Download it (3.0 MB)?",
            new DockReadiness(DockRefusal.PackagesMissing, "build-1", FakeSize).Text);
        Assert.Equal(
            "The Steam files that were downloaded are not the ones this version of Paneport supports. Nothing was installed.",
            DockTexts.PackagesNotSupported);
        Assert.Equal(
            "Steam no longer offers the files that this version of Paneport supports. An update of Paneport may be needed.",
            DockTexts.NoLongerServed);
        Assert.True(new DockReadiness(null, "build-1").CanStart);
    }

    private const long FakeSize = 3_000_000;
}
