// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Covers;
using Paneport.Core.Steam;
using Paneport.Core.Texts;

namespace Paneport.Steam.Apps;

// Reads what the Steam gate needs from an app's information (S2.3.4, steam-service.md section 6):
// its name from the common section, and its Windows depots from the depots section, each with the
// size of its public manifest, its architecture and whether a public manifest is named. A section
// that is missing, or a value that cannot be read, becomes a problem in the result, never an
// exception, so the page shows what it found next to what it did not.
//
// The layout is the one that Steam's app information shows publicly, for example on SteamDB:
// common/name; depots/<id>/config/oslist with a comma-separated list such as "windows,macos",
// config/osarch, name, maxsize, and manifests/public, which is either the manifest ID itself or a
// section with gid, size and download.
internal static class AppInfoReader
{
    public static SteamAppInfo Read(uint appId, KeyValueNode? info)
    {
        var problems = new List<string>();
        if (info is null)
        {
            problems.Add("Steam returned no information for the app.");
            return new SteamAppInfo(appId, Name: null, [], problems);
        }

        var name = info["common"]?["name"]?.Value;
        if (info["common"] is null)
        {
            problems.Add("The app's information has no common section.");
        }
        else if (string.IsNullOrWhiteSpace(name))
        {
            problems.Add("The app's information names no app name.");
            name = null;
        }

        var appOsList = info["common"]?["oslist"]?.Value;
        var depots = new List<SteamDepotInfo>();
        if (info["depots"] is not { } depotSection)
        {
            problems.Add("The app's information has no depots section.");
        }
        else
        {
            foreach (var depot in depotSection.Children)
            {
                if (ReadDepot(depot, appOsList, problems) is { } read)
                {
                    depots.Add(read);
                }
            }

            if (depots.Count == 0)
            {
                problems.Add("The app's information lists no Windows depot.");
            }
        }

        return new SteamAppInfo(appId, name, depots, problems);
    }

    // A depot with Windows content, or null for an entry that is no depot or holds no Windows
    // content. Entries of the depots section that are not numbered, such as branches, are no depots.
    private static SteamDepotInfo? ReadDepot(KeyValueNode depot, string? appOsList, List<string> problems)
    {
        if (!uint.TryParse(depot.Name, NumberStyles.None, CultureInfo.InvariantCulture, out var depotId) || depotId == 0)
        {
            return null;
        }

        if (!HoldsWindowsContent(depot, appOsList))
        {
            return null;
        }

        var manifests = depot["manifests"];
        var publicManifest = manifests?["public"];
        var hasPublicManifest = ReadManifestId(publicManifest) is not null;
        if (!hasPublicManifest)
        {
            problems.Add(string.Create(CultureInfo.InvariantCulture, $"Depot {depotId} names no public manifest."));
        }

        var size = ReadNumber(publicManifest?["size"]) ?? ReadNumber(depot["maxsize"]);
        if (size is null)
        {
            problems.Add(string.Create(CultureInfo.InvariantCulture, $"Depot {depotId} gives no size."));
        }

        var architecture = depot["config"]?["osarch"]?.Value;
        return new SteamDepotInfo(
            depotId,
            string.IsNullOrWhiteSpace(depot["name"]?.Value) ? null : depot["name"]!.Value,
            size,
            string.IsNullOrWhiteSpace(architecture) ? null : architecture,
            hasPublicManifest);
    }

    // The public manifest's ID, from its older form, a value, or its newer one, a section with gid.
    public static ulong? ReadManifestId(KeyValueNode? publicManifest) =>
        publicManifest is null ? null : ReadNumber(publicManifest.Value is not null ? publicManifest : publicManifest["gid"]);

    // The one rule for Windows content (steam-service.md section 6, library-and-downloads.md
    // section 3): a depot holds it when its oslist names windows, or when it has none and the app's
    // own oslist names windows or is missing, which means every platform.
    internal static bool HoldsWindowsContent(KeyValueNode depot, string? appOsList)
    {
        var osList = depot["config"]?["oslist"]?.Value;
        if (string.IsNullOrWhiteSpace(osList))
        {
            osList = appOsList;
        }

        if (string.IsNullOrWhiteSpace(osList))
        {
            return true;
        }

        return osList.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Contains("windows", StringComparer.OrdinalIgnoreCase);
    }

    // Reads what the library needs from an app's information (library-and-downloads.md sections 3
    // and 4). Returns null when nothing useful is in it: no information, or neither a common nor a
    // depots section. Text where a section is expected, numbers out of range and missing parts
    // never throw; a depot whose fields cannot be read is left out. missingToken says that Steam
    // marked the information as incomplete.
    public static LibraryAppInfo? ReadLibraryApp(uint appId, KeyValueNode? info, bool missingToken = false)
    {
        if (info is null || (!IsSection(info["common"]) && !IsSection(info["depots"])))
        {
            return null;
        }

        var common = IsSection(info["common"]) ? info["common"] : null;
        var name = common?["name"]?.Value;
        var type = common?["type"]?.Value?.Trim().ToLowerInvariant() ?? string.Empty;
        var installFolder = info["config"]?["installdir"]?.Value;
        var depots = new List<LibraryDepotInfo>();
        if (info["depots"] is { } section && IsSection(section))
        {
            var appOsList = common?["oslist"]?.Value;
            foreach (var depot in section.Children)
            {
                if (ReadLibraryDepot(depot, appOsList) is { } read)
                {
                    depots.Add(read);
                }
            }
        }

        var build = ReadNumber(info["depots"]?["branches"]?["public"]?["buildid"]);
        return new LibraryAppInfo(
            appId,
            string.IsNullOrWhiteSpace(name) ? string.Create(CultureInfo.InvariantCulture, $"App {appId}") : name.Trim(),
            type,
            string.IsNullOrWhiteSpace(installFolder) ? null : installFolder,
            build is <= uint.MaxValue ? (uint?)build : null,
            depots,
            CoverOf(common),
            ReadFacts(info, missingToken));
    }

    // What Steam says for the signs of CEG and the program (C-0007 section 5, steam-service.md
    // section 6). Valve describes neither the keys nor the parts of a launch option, so their names
    // rest on public descriptions, and what stands there is kept without judging it.
    private static SteamAppFacts ReadFacts(KeyValueNode info, bool missingToken)
    {
        var config = ConfigOf(info);
        var launch = config?["launch"]?.Children.Where(IsSection).Select(ReadLaunchOption).ToList();
        return new SteamAppFacts(missingToken, config is not null, ReadKeys(info, missingToken), launch ?? []);
    }

    // The keys of an app that may mark CEG: found where the config section holds one of the whole
    // name, and not found only where the information was read whole. Without it, without its config
    // section or with a missing token, a key that is not there is not read.
    public static SteamCegKeys ReadKeys(KeyValueNode? info, bool missingToken)
    {
        var config = info is null ? null : ConfigOf(info);
        SteamKeyState stateOf(string name) =>
            config?[name] is not null ? SteamKeyState.Found
            : config is null || missingToken ? SteamKeyState.NotRead
            : SteamKeyState.NotFound;

        return new SteamCegKeys(stateOf("cegpublickey"), stateOf("checkguid"), stateOf("checkguids"));
    }

    private static KeyValueNode? ConfigOf(KeyValueNode info) => IsSection(info["config"]) ? info["config"] : null;

    // One launch option with its parts and the conditions of its own config section. A part without
    // a member of its own is kept by its name. A condition that Paneport does not know is kept as
    // such, and so is a known part or condition that is a section where a value is expected, or
    // that stands there twice, so that nothing is read past.
    private static SteamLaunchOption ReadLaunchOption(KeyValueNode option)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var parts = new List<SteamLaunchPart>();
        var conditions = new List<SteamLaunchPart>();
        void keep(KeyValueNode node, bool known, List<SteamLaunchPart> others)
        {
            var name = node.Name.ToLowerInvariant();
            if (!known)
            {
                others.Add(new SteamLaunchPart(node.Name, node.Value));
            }
            else if (node.Value is null || !values.TryAdd(name, node.Value))
            {
                conditions.Add(new SteamLaunchPart(node.Name, node.Value));
            }
        }

        foreach (var node in option.Children)
        {
            if (string.Equals(node.Name, "config", StringComparison.OrdinalIgnoreCase) && IsSection(node))
            {
                foreach (var condition in node.Children)
                {
                    keep(condition, condition.Name.ToLowerInvariant() is "oslist" or "osarch" or "betakey" or "ownsdlc", conditions);
                }
            }
            else
            {
                keep(node, node.Name.ToLowerInvariant() is "executable" or "arguments" or "workingdir" or "type" or "description", parts);
            }
        }

        return new SteamLaunchOption(
            values.GetValueOrDefault("executable"),
            values.GetValueOrDefault("arguments"),
            values.GetValueOrDefault("workingdir"),
            values.GetValueOrDefault("type"),
            values.GetValueOrDefault("description"),
            values.GetValueOrDefault("oslist"),
            values.GetValueOrDefault("osarch"),
            values.GetValueOrDefault("betakey"),
            values.GetValueOrDefault("ownsdlc"),
            parts,
            conditions);
    }

    // The cover's file (C-0007 section 4): in the language of the interface, else in English, else in the first one that
    // is there, and the larger picture before the smaller one. This layout is known from public descriptions only
    // (library-and-downloads.md section 17), so whatever else stands there means that there is no cover.
    private static string? CoverOf(KeyValueNode? common)
    {
        var capsule = common?["library_assets_full"]?["library_capsule"];
        KeyValueNode?[] sizes = [capsule?["image2x"], capsule?["image"]];
        string[] languages = UiLanguage.IsChinese ? ["schinese", "english"] : ["english"];
        return languages.SelectMany(language => sizes.Select(size => size?[language]))
            .Concat(sizes.SelectMany(size => size?.Children ?? []))
            .Select(node => node?.Value)
            .FirstOrDefault(CoverFile.IsName);
    }

    // The public manifest and size of a depot as another app's information names it, for a depot
    // that this app takes from it. Both are null when the other app does not list the depot.
    public static (ulong? ManifestId, ulong? Size) ReadDepotManifest(KeyValueNode? info, uint depotId)
    {
        var depot = info?["depots"]?[depotId.ToString(CultureInfo.InvariantCulture)];
        return depot is null ? (null, null) : (ManifestOf(depot), SizeOf(depot));
    }

    private static LibraryDepotInfo? ReadLibraryDepot(KeyValueNode depot, string? appOsList)
    {
        if (!uint.TryParse(depot.Name, NumberStyles.None, CultureInfo.InvariantCulture, out var depotId) || depotId == 0 || !IsSection(depot))
        {
            return null;
        }

        if (!TryReadOptionalId(depot["dlcappid"], out var dlc) || !TryReadOptionalId(depot["depotfromapp"], out var fromApp))
        {
            return null;
        }

        var config = depot["config"];
        var architecture = config?["osarch"]?.Value?.Trim() switch
        {
            "64" => 64,
            "32" => 32,
            _ => (int?)null,
        };
        var language = config?["language"]?.Value;
        return new LibraryDepotInfo(
            depotId,
            ManifestOf(depot),
            SizeOf(depot),
            HoldsWindowsContent(depot, appOsList),
            architecture,
            string.IsNullOrWhiteSpace(language) ? null : language.Trim().ToLowerInvariant(),
            dlc,
            IsSet(config?["lowviolence"]),
            IsSet(depot["sharedinstall"]),
            fromApp);
    }

    private static ulong? ManifestOf(KeyValueNode depot) => ReadManifestId(depot["manifests"]?["public"]);

    // The public manifest's size, or the depot's largest size when the manifest gives none.
    private static ulong? SizeOf(KeyValueNode depot) =>
        ReadNumber(depot["manifests"]?["public"]?["size"]) ?? ReadNumber(depot["maxsize"]);

    private static bool IsSection(KeyValueNode? node) => node is { Children.Count: > 0 };

    private static bool IsSet(KeyValueNode? node) =>
        node?.Value is { } text && ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number != 0;

    // An optional ID: fine when absent or 0, false when a value is there that is no ID.
    private static bool TryReadOptionalId(KeyValueNode? node, out uint? id)
    {
        id = null;
        if (node is null || string.IsNullOrWhiteSpace(node.Value))
        {
            return node is null || node.Children.Count == 0;
        }

        if (!uint.TryParse(node.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
        {
            return false;
        }

        id = parsed == 0 ? null : parsed;
        return true;
    }

    internal static ulong? ReadNumber(KeyValueNode? node) =>
        node?.Value is { } text
            && ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number > 0
            ? number
            : null;
}
