// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Security;

namespace Paneport.Core.Prefixes;

/// <summary>
/// The names that only the app can name and that the mask of a prefix's files looks for. They are for one
/// text and are kept nowhere.
/// </summary>
/// <param name="Account">The account name of the saved Steam sign-in, or why there is none.</param>
/// <param name="Devices">The names of the device, as iOS and as the host name give them.</param>
public sealed record PrefixKnownNames(SavedAccountName Account, IReadOnlyList<string> Devices)
{
    /// <summary>Gets the set without a name.</summary>
    public static PrefixKnownNames None { get; } = new(SavedAccountName.NothingSaved, []);

    /// <summary>Says nothing of the names.</summary>
    /// <returns>A fixed text.</returns>
    public override string ToString() => "names to mask";
}
