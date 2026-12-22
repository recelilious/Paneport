// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// Deletes the login state that Valve's client may cache inside a Wine prefix (C-0007 section 3,
/// <c>docs/design/dock-host.md</c>). Paneport runs it at every app launch before a session can start,
/// after a session ends, and when the user signs out.
/// </summary>
/// <remarks>
/// A call never throws: a file that cannot be deleted is counted and the rest goes on. The
/// implementation is <c>Paneport.Steam.ValveClientCache</c>; <see cref="NoValveClientCacheCleaner"/>
/// stands in where there is none.
/// </remarks>
public interface IValveClientCacheCleaner
{
    /// <summary>Cleans every prefix folder under the prefixes folder.</summary>
    /// <returns>What the cleanup did, in counts.</returns>
    ValveCacheCleanResult CleanAllPrefixes();

    /// <summary>
    /// Cleans one prefix. The caller makes sure that no session runs in it: the Dock host's session
    /// has ended.
    /// </summary>
    /// <param name="prefixFolder">The prefix's folder.</param>
    /// <returns>What the cleanup did, in counts.</returns>
    ValveCacheCleanResult CleanPrefix(string prefixFolder);
}

/// <summary>What a cleanup of Valve's cached login state did, in counts; never a path.</summary>
/// <param name="Deleted">How many files were deleted.</param>
/// <param name="Skipped">
/// How many listed names were left alone because they are a link or a folder, or sit behind a link.
/// </param>
/// <param name="Failed">How many files could not be deleted.</param>
public readonly record struct ValveCacheCleanResult(int Deleted, int Skipped, int Failed)
{
    /// <summary>Gets the result of a cleanup that found nothing.</summary>
    public static ValveCacheCleanResult None => default;

    /// <summary>Adds two results.</summary>
    /// <param name="other">The other result.</param>
    /// <returns>The sum.</returns>
    public ValveCacheCleanResult Plus(ValveCacheCleanResult other) =>
        new(Deleted + other.Deleted, Skipped + other.Skipped, Failed + other.Failed);
}
