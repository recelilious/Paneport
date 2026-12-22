// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Frozen;

namespace Paneport.Core.Dock;

/// <summary>
/// The pin table of <c>src/guest/dockhost/client-pins.json</c>: the update server, and for each
/// supported client build the size and SHA-256 of its package files. It is only built by
/// <see cref="ClientPinReader"/>, which has checked every rule (C-0007 section 6).
/// </summary>
public sealed class ClientPinTable
{
    private readonly FrozenDictionary<string, ClientBuildPin> _builds;

    internal ClientPinTable(Uri updateServer, IReadOnlyList<ClientBuildPin> builds)
    {
        UpdateServer = updateServer;
        Builds = builds;
        _builds = builds.ToFrozenDictionary(build => build.Id, StringComparer.Ordinal);
    }

    /// <summary>Gets the table that pins nothing; every package is refused as having no supported build.</summary>
    public static ClientPinTable Empty { get; } = new(new Uri("https://invalid.example/"), []);

    /// <summary>Gets the address of the update server, an absolute https address that ends in a slash.</summary>
    public Uri UpdateServer { get; }

    /// <summary>Gets the supported builds, in file order.</summary>
    public IReadOnlyList<ClientBuildPin> Builds { get; }

    /// <summary>
    /// Gets the build that this app version uses, or null when the table pins none. It is the last one of
    /// the file, where a reviewed change adds a build.
    /// </summary>
    public ClientBuildPin? Current => Builds is [.., var last] ? last : null;

    /// <summary>Finds a pinned build.</summary>
    /// <param name="buildId">The build's identifier; it is compared exactly.</param>
    /// <returns>The build, or null when it is not pinned.</returns>
    public ClientBuildPin? FindBuild(string buildId) =>
        buildId is not null && _builds.TryGetValue(buildId, out var build) ? build : null;

    /// <summary>Finds a pinned package.</summary>
    /// <param name="buildId">The build's identifier.</param>
    /// <param name="file">The served file name; it is compared exactly.</param>
    /// <param name="pin">The pin, when the call returns null.</param>
    /// <returns>Null when the package is pinned, and else why it is not.</returns>
    public ClientPackageRefusal? Find(string buildId, string file, out ClientPackagePin? pin)
    {
        pin = null;
        if (Builds.Count == 0)
        {
            return ClientPackageRefusal.NoSupportedBuild;
        }

        var build = FindBuild(buildId);
        if (build is null)
        {
            return ClientPackageRefusal.UnknownBuild;
        }

        foreach (var package in build.Packages)
        {
            if (string.Equals(package.File, file, StringComparison.Ordinal))
            {
                pin = package;
                return null;
            }
        }

        return ClientPackageRefusal.UnknownFile;
    }
}
