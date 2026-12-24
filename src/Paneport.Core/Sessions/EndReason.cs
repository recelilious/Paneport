// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>A cause of a game's end that <see cref="EndReasonCollector"/> found.</summary>
/// <param name="Cause">The kind of the cause.</param>
/// <param name="Name">
/// The library of <see cref="EndCause.MissingLibrary"/>, or <c>DLL.FUNCTION</c> of
/// <see cref="EndCause.MissingFunction"/>; null for the other kinds.
/// </param>
/// <param name="ExitCode">The exit code that fits the cause, or null for a failed start with none.</param>
public sealed record EndReason(EndCause Cause, string? Name, long? ExitCode)
{
    /// <summary>Says the cause and what the player can do, for the player.</summary>
    /// <returns>Two sentences or more, on one line.</returns>
    public string Describe() => Cause switch
    {
        EndCause.MissingLibrary => LaunchTexts.MissingLibrary(Name ?? string.Empty),
        EndCause.TakenBase => LaunchTexts.TakenBase,
        EndCause.DotNet => LaunchTexts.NeedsDotNet,
        EndCause.MissingFunction => LaunchTexts.MissingFunction(Name ?? string.Empty),
        EndCause.Crash => LaunchTexts.Crashed,
        _ => throw new InvalidOperationException("The cause has no text."),
    };
}
