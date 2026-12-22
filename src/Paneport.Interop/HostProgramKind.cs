// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>What the launched program is to the session (<c>PP_PROGRAM_</c> values of <c>paneport/session.h</c>, version 1.22).</summary>
public enum HostProgramKind
{
    /// <summary>A program of the title, such as the game or its launcher, which keeps the session (<c>PP_PROGRAM_TITLE</c>).</summary>
    Title = 0,

    /// <summary>The Dock host, which starts the title's program and does not keep the session (<c>PP_PROGRAM_DOCK_HOST</c>).</summary>
    DockHost = 1,
}
