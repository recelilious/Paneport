// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Paneport.Core.Sessions;
using Xunit;

namespace Paneport.Core.Tests.Diagnostics;

// The line of the iOS head's NetworkWatch (docs/design/steam-service.md section 8).
public sealed class NetworkPathTextTests
{
    [Fact]
    public void TheLineSaysWhatThePathIs()
    {
        var line = NetworkPathText.Describe(
            NetworkPathStatus.Satisfied,
            wifi: true,
            cellular: false,
            wired: false,
            loopback: false,
            other: true,
            dns: true,
            ipv4: true,
            ipv6: false,
            constrained: false);

        Assert.Equal(
            "The network path is satisfied; interfaces: Wi-Fi, other; DNS: yes; IPv4: yes; IPv6: no; constrained: no.",
            line);
    }

    [Fact]
    public void AllKindsOfInterfaceAreNamedInOneOrder()
    {
        var line = NetworkPathText.Describe(
            NetworkPathStatus.Satisfiable,
            wifi: true,
            cellular: true,
            wired: true,
            loopback: true,
            other: true,
            dns: false,
            ipv4: false,
            ipv6: true,
            constrained: true);

        Assert.Equal(
            "The network path is satisfiable; interfaces: Wi-Fi, cellular, wired, loopback, other; DNS: no; IPv4: no; "
            + "IPv6: yes; constrained: yes.",
            line);
    }

    [Theory]
    [InlineData(NetworkPathStatus.Unsatisfied, "unsatisfied")]
    [InlineData(NetworkPathStatus.Unknown, "unknown")]
    public void APathWithoutAnInterfaceSaysNone(NetworkPathStatus status, string word)
    {
        var line = NetworkPathText.Describe(
            status,
            wifi: false,
            cellular: false,
            wired: false,
            loopback: false,
            other: false,
            dns: false,
            ipv4: false,
            ipv6: false,
            constrained: false);

        Assert.Equal(
            $"The network path is {word}; interfaces: none; DNS: no; IPv4: no; IPv6: no; constrained: no.", line);

        // The export of a session takes the line from the app's log as it is.
        Assert.Equal(line, new PersonalDataRedactor([]).Redact(line));
    }

    // S8.6.6: when downloads on Wi-Fi only wait. A VPN is an interface of another kind, and only expensive over the
    // cellular network. The hotspot of another phone is expensive too, and is reached over Wi-Fi or a cable.
    [Theory]
    [InlineData(NetworkPathStatus.Satisfied, "cellular", true, true)]
    [InlineData(NetworkPathStatus.Satisfied, "cellular", false, true)]
    [InlineData(NetworkPathStatus.Satisfied, "VPN", true, true)]
    [InlineData(NetworkPathStatus.Satisfied, "VPN", false, false)]
    [InlineData(NetworkPathStatus.Satisfied, "Wi-Fi", false, false)]
    [InlineData(NetworkPathStatus.Satisfied, "Wi-Fi", true, false)]
    [InlineData(NetworkPathStatus.Satisfied, "Wi-Fi and cellular", true, false)]
    [InlineData(NetworkPathStatus.Satisfied, "wired", true, false)]
    [InlineData(NetworkPathStatus.Unsatisfied, "cellular", true, false)]
    [InlineData(NetworkPathStatus.Satisfiable, "cellular", true, false)]
    [InlineData(NetworkPathStatus.Unknown, "cellular", true, false)]
    public void OnlyAConnectionOverTheCellularNetworkUsesItsData(
        NetworkPathStatus status, string kinds, bool expensive, bool uses) =>
        Assert.Equal(uses, NetworkPathText.UsesCellularData(
            status,
            wifi: kinds.Contains("Wi-Fi", StringComparison.Ordinal),
            cellular: kinds.Contains("cellular", StringComparison.Ordinal),
            wired: kinds.Contains("wired", StringComparison.Ordinal),
            expensive));

    // S8.6.6: when the Steam session tries again. At the first path of a run it begins by itself.
    [Theory]
    [InlineData(null, "Wi-Fi", NetworkPathStatus.Satisfied, false)]
    [InlineData("none", "Wi-Fi", NetworkPathStatus.Satisfied, true)]
    [InlineData("Wi-Fi", "cellular", NetworkPathStatus.Satisfied, true)]
    [InlineData("Wi-Fi", "Wi-Fi", NetworkPathStatus.Satisfied, false)]
    [InlineData("Wi-Fi", "none", NetworkPathStatus.Unsatisfied, false)]
    [InlineData("none", "on demand", NetworkPathStatus.Satisfiable, false)]
    [InlineData("none", "not known", NetworkPathStatus.Unknown, false)]
    public void OnlyAnotherPathThatCarriesDataIsWorthATry(
        string? before, string now, NetworkPathStatus status, bool worthIt) =>
        Assert.Equal(worthIt, NetworkPathText.IsWorthATry(before, now, status));
}
