// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>Why a game ended, as far as the session knows it (docs/design/session-flow.md section 3).</summary>
public enum EndCause
{
    /// <summary>A library that the program needs was not found.</summary>
    MissingLibrary,

    /// <summary>A program without relocations found its base address taken.</summary>
    TakenBase,

    /// <summary>The program needs .NET, which the runtime does not have.</summary>
    DotNet,

    /// <summary>The program called a Windows function that the runtime does not implement.</summary>
    MissingFunction,

    /// <summary>The program ended with an exception that nothing handled.</summary>
    Crash,
}
