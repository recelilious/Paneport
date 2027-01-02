// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Saves;

/// <summary>One folder that an export made in the Saves folder.</summary>
/// <param name="SourceName">The prefix that it copies, such as <c>shared</c>, or the name of the title in the library.</param>
/// <param name="FolderName">The folder's name in the Saves folder.</param>
/// <param name="Files">How many files it holds.</param>
/// <param name="Bytes">The bytes that were copied, which can differ from the listing's sizes for a file that changed during the export.</param>
public sealed record ExportedSaves(string SourceName, string FolderName, int Files, long Bytes)
{
    /// <summary>Gets whether the folder holds what a title wrote into its own folder, and not what is taken of a prefix.</summary>
    public bool IsTitleFolder { get; init; }
}

/// <summary>What an export did.</summary>
/// <param name="Exports">
/// The folders that it made: one for each prefix with a user folder or something else that an export takes, and one
/// for each title whose own folder holds something to copy, or of which something was put aside. An export of one
/// title leaves out a prefix of which everything came with it.
/// </param>
/// <param name="SkippedLinks">How many symbolic links it left out, which it never follows.</param>
public sealed record SaveExportResult(IReadOnlyList<ExportedSaves> Exports, int SkippedLinks)
{
    /// <summary>
    /// Gets the names of the titles of whose folder nothing was taken, because what came with them could not be
    /// told from the rest.
    /// </summary>
    public IReadOnlyList<string> UnknownTitles { get; init; } = [];

    /// <summary>
    /// Gets whether the player can share the files of every one of <see cref="UnknownTitles"/> from the Files page,
    /// which takes all of an added title's and none of what may be Steam's.
    /// </summary>
    public bool UnknownCanBeShared { get; init; }

    /// <summary>Gets how many files of Steam's look changed and stayed in the app, because they are too large.</summary>
    public int LargeFilesLeft { get; init; }

    /// <summary>Gets how many registry files, keys and values could not be read and were left out.</summary>
    public int RegistryEntriesLeft { get; init; }

    /// <summary>Gets how many files the export copied.</summary>
    public int Files => Exports.Sum(export => export.Files);

    /// <summary>Gets the size of the copied files in bytes.</summary>
    public long Bytes => Exports.Sum(export => export.Bytes);
}

/// <summary>How far an export is.</summary>
/// <param name="CopiedBytes">The bytes copied so far.</param>
/// <param name="TotalBytes">The bytes to copy; never less than the bytes copied.</param>
public readonly record struct SaveExportProgress(long CopiedBytes, long TotalBytes);

/// <summary>
/// A refusal or failure of an export. Its message is for the user and names no path; the exception
/// that caused a failure is its inner exception.
/// </summary>
public sealed class SaveExportException : Exception
{
    /// <summary>Creates the exception.</summary>
    public SaveExportException()
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="message">What to tell the user.</param>
    public SaveExportException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="message">What to tell the user.</param>
    /// <param name="innerException">The cause.</param>
    public SaveExportException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
