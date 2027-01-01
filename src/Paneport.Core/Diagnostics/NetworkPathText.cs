// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Diagnostics;

/// <summary>Whether the system's network path can carry data.</summary>
public enum NetworkPathStatus
{
    /// <summary>The system gives no status.</summary>
    Unknown,

    /// <summary>The path has a usable route.</summary>
    Satisfied,

    /// <summary>The path has no usable route.</summary>
    Unsatisfied,

    /// <summary>The path has no usable route, and a connection attempt may bring one up.</summary>
    Satisfiable,
}

/// <summary>
/// The log line about the system's network path, and what the path and a change of it mean. The line holds yes and no
/// answers only: no interface's name and no address.
/// </summary>
public static class NetworkPathText
{
    /// <summary>Says what the path is, in English, as every log line is.</summary>
    /// <param name="status">Whether the path can carry data.</param>
    /// <param name="wifi">Whether it uses Wi-Fi.</param>
    /// <param name="cellular">Whether it uses the cellular network.</param>
    /// <param name="wired">Whether it uses a wired network.</param>
    /// <param name="loopback">Whether it uses the loopback interface.</param>
    /// <param name="other">Whether it uses an interface of another kind, as a VPN is.</param>
    /// <param name="dns">Whether it can resolve names.</param>
    /// <param name="ipv4">Whether it can route IPv4.</param>
    /// <param name="ipv6">Whether it can route IPv6.</param>
    /// <param name="constrained">Whether it is in Low Data Mode.</param>
    /// <returns>The sentence.</returns>
    public static string Describe(
        NetworkPathStatus status,
        bool wifi,
        bool cellular,
        bool wired,
        bool loopback,
        bool other,
        bool dns,
        bool ipv4,
        bool ipv6,
        bool constrained)
    {
        (bool Used, string Name)[] kinds =
            [(wifi, "Wi-Fi"), (cellular, "cellular"), (wired, "wired"), (loopback, "loopback"), (other, "other")];
        var used = string.Join(", ", kinds.Where(kind => kind.Used).Select(kind => kind.Name));
        var state = status switch
        {
            NetworkPathStatus.Satisfied => "satisfied",
            NetworkPathStatus.Unsatisfied => "unsatisfied",
            NetworkPathStatus.Satisfiable => "satisfiable",
            _ => "unknown",
        };
        return $"The network path is {state}; interfaces: {(used.Length == 0 ? "none" : used)}; DNS: {YesOrNo(dns)}; "
            + $"IPv4: {YesOrNo(ipv4)}; IPv6: {YesOrNo(ipv6)}; constrained: {YesOrNo(constrained)}.";
    }

    /// <summary>
    /// Says whether what had no connection should try again: the path can carry data and is not the one from before,
    /// because the network came back or became another one. The first path of a run is no change.
    /// </summary>
    /// <param name="before">The line of the path before, or null for the first one.</param>
    /// <param name="now">The line of this path.</param>
    /// <param name="status">Whether this path can carry data.</param>
    /// <returns>True when a new try is worth it.</returns>
    public static bool IsWorthATry(string? before, string now, NetworkPathStatus status) =>
        before is not null && before != now && status == NetworkPathStatus.Satisfied;

    /// <summary>
    /// Says whether what the phone sends now uses its cellular data. A VPN over the cellular network shows only as an
    /// expensive path. Another phone's hotspot is expensive too, and counts as the Wi-Fi or the cable that leads to it.
    /// </summary>
    /// <param name="status">Whether the path can carry data.</param>
    /// <param name="wifi">Whether it uses Wi-Fi.</param>
    /// <param name="cellular">Whether it uses the cellular network.</param>
    /// <param name="wired">Whether it uses a wired network.</param>
    /// <param name="expensive">Whether the system calls it expensive.</param>
    /// <returns>True for cellular data, and false without a connection.</returns>
    public static bool UsesCellularData(NetworkPathStatus status, bool wifi, bool cellular, bool wired, bool expensive) =>
        status == NetworkPathStatus.Satisfied && !wifi && !wired && (cellular || expensive);

    private static string YesOrNo(bool value) => value ? "yes" : "no";
}
