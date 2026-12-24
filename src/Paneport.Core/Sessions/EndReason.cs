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
        EndCause.MissingLibrary =>
            $"The game needs a file that was not found: {Name}. Check that the game's folder is complete. It can also be a part of Windows that Paneport does not have.",
        EndCause.TakenBase =>
            "Paneport could not load the game at the place in memory that it needs. Close Paneport in the app switcher, open it again and start the game once more.",
        EndCause.DotNet =>
            "The game needs .NET, which Paneport does not have. You cannot add it to Paneport yourself.",
        EndCause.MissingFunction =>
            $"The game asked for a part of Windows that Paneport does not have: {Name}. No setting adds it. The export of the last session helps to report it.",
        EndCause.Crash =>
            "The game crashed. You can close Paneport, open it again and try once more. If it happens again, the export of the last session helps to report it.",
        _ => throw new InvalidOperationException("The cause has no text."),
    };
}
