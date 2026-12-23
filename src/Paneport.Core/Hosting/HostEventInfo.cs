// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Hosting;

/// <summary>
/// An event of the native host (<c>pp_event_t</c>, C-0005 section 2). Version 1 of the interface
/// defines no kind yet; each later function group defines its kinds and what the other values
/// hold for them.
/// </summary>
/// <param name="Kind">Which event this is.</param>
/// <param name="Code">A value whose meaning the kind defines, such as an exit code.</param>
/// <param name="Handle">The handle that the event is about, or 0.</param>
/// <param name="Address">An address whose meaning the kind defines, or 0.</param>
/// <param name="Parent">
/// For an event about a process, the handle of the process that started it; 0 for the program that the
/// app launched and for every other event.
/// </param>
/// <param name="LeftBehind">
/// For the end of the session, how many of its processes were left behind, whose memory stays in use until
/// the app restarts; else 0.
/// </param>
/// <param name="Role">
/// For an event about a process, what its program is to the session; <see cref="ProgramRole.Title"/>, the
/// value 0, for every other event.
/// </param>
public readonly record struct HostEventInfo(
    uint Kind,
    long Code,
    ulong Handle,
    ulong Address,
    ulong Parent = 0,
    uint LeftBehind = 0,
    ProgramRole Role = ProgramRole.Title);
