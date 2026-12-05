// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;

namespace Paneport.Core.Library;

/// <summary>A folder that the user may import, as <see cref="GameImporter.InspectAsync"/> found it.</summary>
/// <param name="SourceFolder">The folder's full path. It is never logged or shown.</param>
/// <param name="SuggestedName">A name for the title: the reviewed entry's, or the folder's.</param>
/// <param name="Programs">
/// The folder's <c>.exe</c> files, relative with forward slashes, the shallowest first.
/// </param>
/// <param name="TotalBytes">The size of the folder's files.</param>
/// <param name="FreeBytes">The free space of the app's volume, or null when it cannot be read.</param>
/// <param name="Moves">
/// True when the folder lies inside the app container, so that the import moves it instead of copying it.
/// </param>
/// <param name="Match">
/// The reviewed local title whose program the folder holds, or null; then the import takes its
/// identity and program.
/// </param>
public sealed record ImportCandidate(
    string SourceFolder,
    string SuggestedName,
    IReadOnlyList<string> Programs,
    long TotalBytes,
    long? FreeBytes,
    bool Moves,
    ReviewedMatch? Match)
{
    /// <summary>
    /// Gets whether the volume has no room for the copy. A move needs none, and unknown free space
    /// does not stop an import.
    /// </summary>
    public bool LacksSpace => !Moves && FreeBytes is { } free && free < TotalBytes + GameImporter.SpaceMargin;
}

/// <summary>A reviewed local title (C-0008 section 1) whose program a folder holds.</summary>
/// <param name="Id">The reviewed entry's identity.</param>
/// <param name="Name">The reviewed entry's name.</param>
/// <param name="Program">The program whose hash the entry lists, relative to the folder.</param>
public sealed record ReviewedMatch(TitleId Id, string? Name, string Program);

/// <summary>How far a copy has come.</summary>
/// <param name="CopiedBytes">The bytes copied so far.</param>
/// <param name="TotalBytes">The bytes to copy.</param>
public readonly record struct ImportProgress(long CopiedBytes, long TotalBytes);

/// <summary>
/// A refusal or failure of an import, a removal or a change of a local title. Its message is for the
/// user and names no path.
/// </summary>
public sealed class ImportException : Exception
{
    /// <summary>Creates the exception.</summary>
    public ImportException()
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="message">What to tell the user.</param>
    public ImportException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="message">What to tell the user.</param>
    /// <param name="innerException">The cause.</param>
    public ImportException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
