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

    /// <summary>Gets the table that holds the candidate and nothing else.</summary>
    public ClientPinTable Table { get; }

    /// <summary>Makes a candidate with <see cref="ClientBuildPin.CreateCandidate"/>, by the rules for a pinned build.</summary>
    /// <param name="updateServer">The update server of the shipped pin table.</param>
    /// <param name="version">The build's version.</param>
    /// <param name="packages">The plain zips, at least one.</param>
    /// <returns>The candidate.</returns>
    /// <exception cref="ArgumentException">A value breaks a rule.</exception>
    public static DockTryCandidate Create(Uri updateServer, string version, IReadOnlyList<ClientPackagePin> packages)
    {
        var build = ClientBuildPin.CreateCandidate(version, packages);
        return new DockTryCandidate(ClientPinTable.ForCandidate(updateServer, build), build);
    }
}
