// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// What a program is to the session: the launched one as <see cref="HostProcessOptions.Kind"/> says,
/// and every one as the events of its process say, in <see cref="HostEvent.Role"/>
/// (<c>PP_PROGRAM_</c> values of <c>paneport/session.h</c>, version 1.23).
/// </summary>
public enum HostProgramKind
{
    /// <summary>
    /// A program of the title, such as the game or its launcher, which keeps the session
    /// (<c>PP_PROGRAM_TITLE</c>). Every program that another one starts is one, unless it is a helper.
    /// </summary>
    Title = 0,

    /// <summary>The Dock host, which starts the title's program and does not keep the session (<c>PP_PROGRAM_DOCK_HOST</c>).</summary>
    DockHost = 1,

    /// <summary>
    /// A helper, which <see cref="HostSessionOptions.HelperPrograms"/> names and which does not keep the
    /// session (<c>PP_PROGRAM_HELPER</c>). The host refuses a launch of this kind, since the launched
    /// program is never a helper.
    /// </summary>
    Helper = 2,
}
