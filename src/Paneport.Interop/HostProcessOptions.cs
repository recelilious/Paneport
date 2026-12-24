// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>The settings of <see cref="HostSession.Launch"/> (<c>pp_process_config_t</c> of <c>paneport/session.h</c>).</summary>
public sealed record HostProcessOptions
{
    /// <summary>
    /// Gets the absolute path of the host folder that holds the program, or null when
    /// <see cref="Program"/> is a Windows path on a drive of the prefix.
    /// </summary>
    public string? ProgramFolder { get; init; }

    /// <summary>
    /// Gets the program: a path relative to <see cref="ProgramFolder"/>, such as
    /// <c>console.exe</c>, or, when the folder is null, an absolute Windows path.
    /// </summary>
    public required string Program { get; init; }

    /// <summary>
    /// Gets the program's arguments. An argument is not empty and holds no NUL character, because
    /// the host's block format cannot carry either. The block is at most 32 KiB in UTF-8, which
    /// the host checks. The default is empty.
    /// </summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>
    /// Gets the folder that the program starts in, relative to <see cref="ProgramFolder"/>: <c>.</c>
    /// for that folder itself, or an existing folder below it, such as <c>data/en</c>. The default is
    /// null, the folder that holds the program.
    /// </summary>
    public string? WorkingFolder { get; init; }

    /// <summary>
    /// Gets whether the host captures the program's standard output and standard error and
    /// delivers them to the log handler, line by line. The default is true; false discards both.
    /// </summary>
    public bool CaptureOutput { get; init; } = true;

    /// <summary>Gets what the program is to the session. The default is <see cref="HostProgramKind.Title"/>.</summary>
    public HostProgramKind Kind { get; init; } = HostProgramKind.Title;
}
