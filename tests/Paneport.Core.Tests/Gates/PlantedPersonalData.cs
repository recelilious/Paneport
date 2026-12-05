// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Sessions;
using Xunit;

namespace Paneport.Core.Tests.Gates;

// A value of each kind that C-0012 section 4 forbids in a record, made at run time, so that the
// repository holds none. Each stands on a line of its own, as in a report.
internal static class PlantedPersonalData
{
    // What only the app can name, which the redactor is given: the head the device's name and the
    // re-signed bundle identifier, the desktop head the user's name, and the Steam gate page the
    // account name. Without the entitlement for the user's own device name, iOS gives "iPhone".
    internal static string DeviceName { get; } = string.Concat("Quill", "feather");

    internal static string AccountName { get; } = string.Concat("bramble", "wick_88");

    private static string TeamIdentifier { get; } = string.Concat("QZ9", "8XY76WV");

    private static string BundleIdentifier { get; } = string.Join('.', "org", "sample", "paneport", TeamIdentifier);

    private static string RealName { get; } = string.Concat("Orla ", "Vantongeren");

    // Every kind of C-0012 section 4, the line that plants it and the part that must not stay.
    internal static IReadOnlyList<(string Kind, string Line, string Secret)> Lines { get; } = Make();

    internal static PersonalDataRedactor Redactor() =>
        new(["iPhone", DeviceName, BundleIdentifier, RealName, AccountName]);

    internal static void AssertNoneIn(string text) =>
        Assert.All(Lines, planted => Assert.False(
            text.Contains(planted.Secret, StringComparison.OrdinalIgnoreCase), $"{planted.Kind} stayed in:\n{text}"));

    private static List<(string, string, string)> Make()
    {
        var udid = string.Concat("0000", Digits(4), "-", Hex(16));
        var ecid = Hex(14);
        var serial = string.Concat("F2LXK", Digits(2), "QRSTU");
        var named = string.Concat("Tamsin", "'s ", "iPhone");
        var email = string.Concat("tamsin.q", "@", "mailhost", ".org");
        var team = string.Concat("AB1", "2CD34EF");
        var steamId = string.Concat("7656119", Digits(10));
        var ipv4 = string.Join('.', 192, 168, 14, 27);
        var ipv6 = string.Join(':', "fe80", "", "1c2b", "3d4e", "5f60", "7182");
        var jwt = string.Join('.', "eyJ" + Hex(12), "eyJ" + Hex(12), Hex(12));
        var token = Hex(20);
        var depotKey = Hex(64);
        var requestCode = Digits(19);
        var devicePath = string.Join('/', "", "private", "var", "mobile", "Containers", "Data", "Application", Hex(8));
        var profile = string.Join('\\', "C:", "Users", "orla");
        return
        [
            ("UDID", $"Note: {udid}", udid),
            ("ECID", $"ECID: {ecid}", ecid),
            ("serial number", $"Serial number: {serial}", serial),
            ("device name that only the app can name", $"Note: {DeviceName}", DeviceName),
            ("device name as iOS gives it by default", $"Note: {named}", named.Split('\'')[0]),
            ("Apple ID", $"Note: {email}", email),
            ("team identifier", $"Team ID: {team}", team),
            ("application-identifier prefix", $"Note: {team}.org.sample.app", team),
            ("re-signed bundle identifier", $"Note: {BundleIdentifier}", BundleIdentifier),
            ("Steam account name", $"Note: signed in as {AccountName}", AccountName),
            ("Steam ID", $"Note: {steamId}", steamId),
            ("IPv4 address", $"Note: {ipv4}", ipv4),
            ("IPv6 address", $"Note: {ipv6}", ipv6),
            ("access token", $"Note: {jwt}", jwt),
            ("refresh token", $"Refresh token: {token}", token),
            ("depot key", $"Depot key: {depotKey}", depotKey),
            ("manifest request code", $"Manifest request code: {requestCode}", requestCode),
            ("real name", $"Note: {RealName}", RealName),
            ("local path of the device", $"Note: {devicePath}", devicePath),
            ("local path of a computer", $"Note: {profile}", profile),
        ];
    }

    // Digits and hexadecimal digits in an order that no other value of these tests holds.
    private static string Digits(int count) =>
        string.Concat(Enumerable.Range(0, count).Select(index => (char)('0' + ((index * 3) + 7) % 10)));

    private static string Hex(int count) =>
        string.Concat(Enumerable.Range(0, count).Select(index => "0123456789abcdef"[((index * 7) + 3) % 16]));
}
