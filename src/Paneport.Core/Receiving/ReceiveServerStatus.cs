// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Receiving;

/// <summary>Where the server stands.</summary>
internal enum ReceiveServerState
{
    /// <summary>It does not listen.</summary>
    Closed,

    /// <summary>It listens, and no computer has typed the code.</summary>
    Waiting,

    /// <summary>It listens, and one browser has the session.</summary>
    Connected,

    /// <summary>The code was wrong too many times, so it listens no more until another code is asked for.</summary>
    TooManyCodes,
}

/// <summary>How the server stands at one moment.</summary>
/// <param name="State">Where it stands.</param>
/// <param name="Address">What the player types, such as "http://" and an address with its port, or null while closed.
/// </param>
/// <param name="Code">The code that a computer has to type.</param>
/// <param name="LastHeard">TimeProvider timestamp of the last bytes from the connected browser, or 0.</param>
/// <param name="LastTaken">
/// TimeProvider timestamp of the last bytes of a list or a part from the connected browser, or 0. A browser that only
/// asks leaves it where it is.
/// </param>
/// <param name="HasToldDone">
/// Whether an answer with the step done went out since the last list, and its connection has ended.
/// </param>
/// <param name="HasList">
/// Whether the last list of this session was taken. A transfer that still awaits parts is not under
/// way without it.
/// </param>
internal sealed record ReceiveServerStatus(
    ReceiveServerState State,
    string? Address,
    string Code,
    long LastHeard,
    long LastTaken,
    bool HasToldDone,
    bool HasList);
