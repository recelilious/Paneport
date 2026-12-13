// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Steam.Apps;
using Paneport.Steam.Ports;
using Paneport.Steam.Session;
using static Paneport.Steam.Tests.Fakes.SyntheticContent;

namespace Paneport.Steam.Tests.Fakes;

// Library data made by the tests: apps, depots and packages with made-up IDs far above any that
// Steam has assigned, and the licenses that own them (library-and-downloads.md section 3).
internal static class LibrarySamples
{
    public const uint FirstApp = 4_100_000_200;
    public const uint FirstDepot = 4_100_001_200;
    public const uint FirstPackage = 4_100_002_200;

    private static string Text(ulong number) => number.ToString(CultureInfo.InvariantCulture);

    // A depot as app information gives it. The manifest is the newer section with gid and size
    // unless oldForm asks for the older text value.
    public static KeyValueNode Depot(
        uint id,
        string? oslist = "windows",
        string? osarch = null,
        string? language = null,
        bool lowViolence = false,
        uint? dlcAppId = null,
        bool sharedInstall = false,
        uint? fromApp = null,
        ulong? manifest = null,
        ulong? size = null,
        ulong? maxSize = null,
        bool oldForm = false)
    {
        var children = new List<KeyValueNode>();
        var config = new List<KeyValueNode>();
        AddIf(config, "oslist", oslist);
        AddIf(config, "osarch", osarch);
        AddIf(config, "language", language);
        AddIf(config, "lowviolence", lowViolence ? "1" : null);
        if (config.Count > 0)
        {
            children.Add(Section("config", [.. config]));
        }

        AddIf(children, "dlcappid", dlcAppId?.ToString(CultureInfo.InvariantCulture));
        AddIf(children, "sharedinstall", sharedInstall ? "1" : null);
        AddIf(children, "depotfromapp", fromApp?.ToString(CultureInfo.InvariantCulture));
        AddIf(children, "maxsize", maxSize is { } max ? Text(max) : null);
        if (manifest is { } gid)
        {
            children.Add(oldForm
                ? Section("manifests", Value("public", Text(gid)))
                : Section("manifests", Section("public", Value("gid", Text(gid)), Value("size", Text(size ?? 1000)), Value("download", "500"))));
        }

        return children.Count > 0 ? Section(Text(id), [.. children]) : Value(Text(id), "1");
    }

    // An app's information with a name, a type, an install folder, a build and depots.
    public static KeyValueNode App(
        string name,
        string type = "Game",
        string? installDir = "lantern-test",
        uint? build = 100,
        string? appOsList = null,
        params KeyValueNode[] depots)
    {
        var common = new List<KeyValueNode> { Value("name", name), Value("type", type) };
        AddIf(common, "oslist", appOsList);
        var depotSection = new List<KeyValueNode>(depots);
        if (build is { } id)
        {
            depotSection.Add(Section("branches", Section("public", Value("buildid", Text(id)))));
        }

        var root = new List<KeyValueNode> { Section("common", [.. common]), Section("depots", [.. depotSection]) };
        if (installDir is not null)
        {
            root.Add(Section("config", Value("installdir", installDir)));
        }

        return Section("appinfo", [.. root]);
    }

    public static PackageContent Package(uint id, uint[] apps, uint[] depots) => new(id, apps, depots);

    public static SteamLicense License(uint package, ulong token = 0, uint owner = 0, SteamLicenseFlags flags = SteamLicenseFlags.None) =>
        new(package, token, owner, flags);

    private static void AddIf(List<KeyValueNode> list, string name, string? value)
    {
        if (value is not null)
        {
            list.Add(Value(name, value));
        }
    }
}
