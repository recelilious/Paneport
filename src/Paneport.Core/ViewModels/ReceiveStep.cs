// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels;

/// <summary>Where the page that receives from a computer stands.</summary>
public enum ReceiveStep
{
    /// <summary>The phone does not listen yet.</summary>
    Opening,

    /// <summary>It listens, and shows the address and the code.</summary>
    Waiting,

    /// <summary>
    /// The address is another one than before, and no computer has typed the new code.
    /// </summary>
    AddressChanged,

    /// <summary>A computer has typed the code, and nothing of it is under way.</summary>
    Connected,

    /// <summary>
    /// The computer chose something that differs from what has arrived, and the player is asked.
    /// </summary>
    FolderChanged,

    /// <summary>
    /// The files arrive, or all of them are there and the next page is about to come.
    /// </summary>
    Receiving,

    /// <summary>The computer has not been heard for a while.</summary>
    CutOff,

    /// <summary>A zip has arrived.</summary>
    ZipArrived,

    /// <summary>The phone has no address that a computer could reach.</summary>
    NoNetwork,

    /// <summary>The phone has too little free space.</summary>
    NoRoom,

    /// <summary>The code was wrong too many times.</summary>
    TooManyCodes,

    /// <summary>A Windows session starts or runs.</summary>
    ProgramRuns,

    /// <summary>No port could be listened on.</summary>
    NotOpened,
}
