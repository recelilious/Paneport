// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// An event of the native host (<c>pp_event_t</c>, C-0005 section 2). Version 1.0 of the
/// interface defines no kind; each later function group defines its kinds and what the other
/// values hold for them.
/// </summary>
/// <param name="Kind">Which event this is.</param>
/// <param name="Code">A value whose meaning the kind defines, such as an exit code.</param>
/// <param name="Handle">The handle that the event is about, or 0.</param>
/// <param name="Address">An address whose meaning the kind defines, or 0.</param>
/// <param name="Parent">
/// For an event about a process, the handle of the process that started it, or 0 for the program that
/// the host launched. A host older than version 1.23 reports 0.
/// </param>
/// <param name="LeftBehind">
/// For the session-ended event, how many processes were left behind: one of their threads had not
/// ended within a bounded wait, so their memory stays in use until the app restarts. A host older than
/// version 1.23 reports 0.
/// </param>
/// <param name="Role">
/// For an event about a process, what it is to the session. The game of a session that the Dock host
/// opened, for instance, is a program of the title whose <paramref name="Parent"/> is not 0. It is
/// <see cref="HostProgramKind.Title"/>, the value 0, for every other event and from a host older than
/// version 1.23.
/// </param>
public readonly record struct HostEvent(
    uint Kind,
    long Code,
    ulong Handle,
    ulong Address,
    ulong Parent = 0,
    uint LeftBehind = 0,
    HostProgramKind Role = HostProgramKind.Title);
