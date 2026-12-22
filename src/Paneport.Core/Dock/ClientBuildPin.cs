// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>One supported build of Valve's client and the package files that make it up.</summary>
/// <remarks>
/// <see cref="ClientPinReader"/> makes the builds that the app supports, always with the pins of the
/// library and of the unpacked list. <see cref="CreateCandidate"/> makes a build without the two, for a
/// test of a build whose values nobody knows yet (<c>docs/design/dock-host.md</c> section 7.2).
/// </remarks>
public sealed record ClientBuildPin
{
    /// <summary>Creates the pins of a supported build.</summary>
    /// <param name="id">The build's identifier, with only letters, digits, dot, underscore and hyphen.</param>
    /// <param name="packages">The pinned package files, with no name twice.</param>
    /// <param name="library">The pin of the library that the Dock host loads, which one of the packages holds.</param>
    /// <param name="unpackedListSha256">The SHA-256 of the list of every file that the packages give, as 64 lowercase hex digits; <c>docs/design/dock-host.md</c> section 2.5 says how the list is written.</param>
    public ClientBuildPin(string id, IReadOnlyList<ClientPackagePin> packages, ClientLibraryPin library, string unpackedListSha256)
        : this(id, packages)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(unpackedListSha256);
        Unpacked = new ClientUnpackedPins(library, unpackedListSha256);
    }

    private ClientBuildPin(string id, IReadOnlyList<ClientPackagePin> packages)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(packages);
        Id = id;
        Packages = packages;
    }

    /// <summary>Gets the build's identifier.</summary>
    public string Id { get; }

    /// <summary>Gets the pinned package files, with no name twice.</summary>
    public IReadOnlyList<ClientPackagePin> Packages { get; }

    /// <summary>Gets the pins of what the packages give, or null for a candidate, whose values are not known.</summary>
    public ClientUnpackedPins? Unpacked { get; }

    /// <summary>Gets a value that says whether this build is a candidate.</summary>
    public bool IsCandidate => Unpacked is null;

    /// <summary>
    /// Makes a candidate: a build whose packages are pinned and whose unpacked files are not known yet. The
    /// app never offers one; a test build uses it to learn the two values of <see cref="Unpacked"/>.
    /// </summary>
    /// <param name="id">The build's identifier, by the rules of <see cref="ClientPinReader"/>.</param>
    /// <param name="packages">The pinned package files, at least one, by the same rules.</param>
    /// <returns>The candidate.</returns>
    /// <exception cref="ArgumentException">A value breaks a rule that the pin table's file has to keep.</exception>
    public static ClientBuildPin CreateCandidate(string id, IReadOnlyList<ClientPackagePin> packages)
    {
        ArgumentNullException.ThrowIfNull(packages);
        if (!ClientPinReader.IsSafeName(id))
        {
            throw new ArgumentException("The build id is not allowed.", nameof(id));
        }

        if (packages.Count == 0
            || packages.Any(package => !ClientPinReader.IsSafeName(package.File)
                || package.Size is < 1 or > ClientPinReader.MaxPackageSize
                || !ClientPinReader.IsLowerHex64(package.Sha256))
            || packages.DistinctBy(package => package.File, StringComparer.OrdinalIgnoreCase).Count() != packages.Count)
        {
            throw new ArgumentException("A package pin is not allowed, or there is none.", nameof(packages));
        }

        return new ClientBuildPin(id, [.. packages]);
    }
}
