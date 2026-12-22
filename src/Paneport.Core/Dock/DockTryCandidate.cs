// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>
/// A client build that the device test flavor tries before anything pins it
/// (<c>docs/design/dock-host.md</c> section 10). It never enters the shipped pin table.
/// </summary>
public sealed class DockTryCandidate
{
    private DockTryCandidate(ClientPinTable table, ClientBuildPin build)
    {
        Table = table;
        Build = build;
    }

    /// <summary>Gets the build's version and packages.</summary>
    public ClientBuildPin Build { get; }

    internal ClientPinTable Table { get; }

    /// <summary>Makes a candidate, by the rules that <see cref="ClientPinReader"/> has for a pinned build.</summary>
    /// <param name="updateServer">The update server of the shipped pin table.</param>
    /// <param name="version">The build's version.</param>
    /// <param name="packages">The plain zips, at least one.</param>
    /// <returns>The candidate.</returns>
    /// <exception cref="ArgumentException">A value breaks a rule.</exception>
    public static DockTryCandidate Create(Uri updateServer, string version, IReadOnlyList<ClientPackagePin> packages)
    {
        ArgumentNullException.ThrowIfNull(updateServer);
        ArgumentNullException.ThrowIfNull(packages);
        if (!ClientPinReader.IsSafeName(version))
        {
            throw new ArgumentException("The version is not allowed.", nameof(version));
        }

        if (packages.Count == 0
            || packages.Any(package => !ClientPinReader.IsSafeName(package.File)
                || package.Size is < 1 or > ClientPinReader.MaxPackageSize
                || !ClientPinReader.IsLowerHex64(package.Sha256))
            || packages.DistinctBy(package => package.File, StringComparer.OrdinalIgnoreCase).Count() != packages.Count)
        {
            throw new ArgumentException("A package is not allowed, or there is none.", nameof(packages));
        }

        var build = new ClientBuildPin(version, [.. packages]);
        return new DockTryCandidate(new ClientPinTable(updateServer, [build]), build);
    }
}
