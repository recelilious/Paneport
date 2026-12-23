// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Hosting;

/// <summary>
/// What a program is to the session that it runs in (C-0005 section 2). The values are those of
/// <c>HostProgramKind</c> in Paneport.Interop.
/// </summary>
public enum ProgramRole
{
    /// <summary>A program of the title, such as the game or its launcher. The session goes on while one runs.</summary>
    Title = 0,

    /// <summary>The Dock host, which starts the title's program and does not keep the session.</summary>
    DockHost = 1,

    /// <summary>
    /// A helper, such as the installer of a runtime, which does not keep the session. The program that the
    /// app launches is never one.
    /// </summary>
    Helper = 2,
}
