// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

/// <summary>A Steam title: owned, installed or both.</summary>
/// <param name="AppId">The app ID.</param>
/// <param name="Name">The name.</param>
/// <param name="Type">Steam's type in lowercase, such as <c>game</c>, or an empty text.</param>
/// <param name="Install">How far it is installed, with the progress of a download.</param>
public sealed record SteamTitle(uint AppId, string Name, string Type, InstallState Install)
{
    /// <summary>
    /// Gets whether the latest list of the account holds the title. A title that is not in it can
    /// still be installed, after a sign-out for example.
    /// </summary>
    public bool IsOwned { get; init; }

    /// <summary>Gets whether the title's files are installed, also while an update of them runs.</summary>
    public bool IsInstalled { get; init; }

    /// <summary>
    /// Gets whether an update is known and has not finished. Such a title does not launch
    /// (C-0007 section 4).
    /// </summary>
    public bool IsUpdatePending { get; init; }

    /// <summary>Gets the size of its files in bytes: the installed ones, or those an install brings; null when it is not known.</summary>
    public long? Size { get; init; }

    /// <summary>Gets why the title cannot be installed, in plain words, or null when it can.</summary>
    public string? InstallProblem { get; init; }

    /// <summary>
    /// Gets the times of the install or update that ended last in this run of the app, or null when none
    /// did: nothing keeps them past the run.
    /// </summary>
    public DownloadTimes? LastDownload { get; init; }

    /// <summary>Gets the name of its cover's file, or null when Steam names none.</summary>
    public string? Cover { get; init; }

    /// <summary>Gets the title's identity in the library.</summary>
    public TitleId Id => TitleId.Steam(AppId);
}
