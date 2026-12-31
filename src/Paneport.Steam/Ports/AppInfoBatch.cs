// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Steam.Apps;

namespace Paneport.Steam.Ports;

// What Steam gave for a batch of apps: the information by app ID, and the apps that it gave only an
// address for, from which the information could not be fetched. An app in neither is one that Steam
// left out. MissingToken names the apps whose information Steam marked as incomplete, since it
// wanted an access token that the request did not have.
internal sealed record AppInfoBatch(IReadOnlyDictionary<uint, KeyValueNode> Infos, IReadOnlySet<uint> NotFetched)
{
    public IReadOnlySet<uint> MissingToken { get; init; } = new HashSet<uint>();

    // What a page shows when a step needs the information of one app that could not be fetched.
    internal static string NotFetchedMessage => SteamTexts.NotFetched;
}
