// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Diagnostics;

/// <summary>
/// Tells when the phone's network came back: the system's path carried no data and now it does
/// (<c>docs/design/steam-service.md</c> section 4). Another network in the place of one that worked is no return, and
/// neither is the first path of a run. It is used by one thread at a time.
/// </summary>
public sealed class NetworkReturn
{
    private bool _wasAway;

    /// <summary>Takes the next state of the path.</summary>
    /// <param name="status">Whether the path can carry data. An unknown state changes nothing.</param>
    /// <returns>True when the network came back with it.</returns>
    public bool Note(NetworkPathStatus status)
    {
        if (status == NetworkPathStatus.Unknown)
        {
            return false;
        }

        var carries = status == NetworkPathStatus.Satisfied;
        var returned = carries && _wasAway;
        _wasAway = !carries;
        return returned;
    }
}
