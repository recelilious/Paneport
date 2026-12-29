// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;

namespace Paneport.Core.Prefixes;

/// <summary>
/// Makes a Wine prefix from the template that the app bundle holds, and brings it up to date when a
/// newer template ships (docs/design/runtime-ios.md section 7).
/// </summary>
public interface IPrefixInstaller
{
    /// <summary>
    /// Makes sure that a prefix exists and comes from the bundled template. The work runs on a
    /// worker thread; the caller may be the UI thread. Runs are serialized, so a call made while
    /// another runs waits for it and then finds the prefix current.
    /// </summary>
    /// <param name="prefixName">The prefix's folder name below the prefixes folder, such as <see cref="PrefixNames.Shared"/>.</param>
    /// <param name="cancellationToken">
    /// Stops the run between two files. The prefix is then whole or in a state that the next run repairs.
    /// </param>
    /// <returns>What the run did. A failure is a result, not an exception.</returns>
    Task<PrefixInstallResult> InstallAsync(string prefixName, CancellationToken cancellationToken);

    /// <summary>Gets the full path of a prefix's folder, which may not exist yet.</summary>
    /// <param name="prefixName">The prefix's folder name.</param>
    /// <returns>The folder's full path, for the session's start.</returns>
    string PathOf(string prefixName);

    /// <summary>
    /// Deletes the Windows files that a title has of its own, never the shared ones. Their folder
    /// first gets a name that no code takes for a prefix, in one rename, and then it goes with
    /// everything in it. No symbolic link is followed. It takes its turn among the runs of
    /// <see cref="InstallAsync"/>, and what cannot be deleted goes with the first of those in a
    /// later run of the app.
    /// </summary>
    /// <param name="id">The title.</param>
    /// <param name="isSessionThere">
    /// Whether a Windows session is there, which may use the files. It is asked on a worker thread,
    /// once it is this call's turn.
    /// </param>
    /// <param name="cancellationToken">Gives up the wait for the turn.</param>
    /// <returns>
    /// False when nothing was changed: a session is there, or the folder cannot be renamed.
    /// </returns>
    Task<bool> DeleteOwnAsync(TitleId id, Func<bool> isSessionThere, CancellationToken cancellationToken);
}

/// <summary>The names of the prefixes that Paneport makes.</summary>
public static class PrefixNames
{
    /// <summary>
    /// The prefix that every title shares by default (C-0004 section 4). No code fixed a name before
    /// the installer, so this is the name that it gives.
    /// </summary>
    public const string Shared = "shared";

    /// <summary>Gets the name of the prefix in which a title runs.</summary>
    /// <param name="id">The title.</param>
    /// <param name="mode">Whether it runs in the shared one or in one of its own.</param>
    /// <returns>The prefix's folder name below the prefixes folder.</returns>
    public static string Of(TitleId id, PrefixMode mode)
    {
        ArgumentNullException.ThrowIfNull(id);
        return mode == PrefixMode.Isolated ? id.ToString() : Shared;
    }
}
