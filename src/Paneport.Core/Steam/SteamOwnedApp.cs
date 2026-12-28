// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>An app that the account owns and that has a Windows depot.</summary>
/// <param name="AppId">The app's ID.</param>
/// <param name="Name">The app's name.</param>
/// <param name="Type">The app's type in lowercase, such as <c>game</c>, or an empty text.</param>
/// <param name="InstallFolder">The name of the install folder as Steam gives it, not checked yet; null when none is given.</param>
/// <param name="BuildId">The public branch's build, or null.</param>
/// <param name="Depots">Every depot of the app, in the order of the app's information.</param>
public sealed record SteamOwnedApp(
    uint AppId,
    string Name,
    string Type,
    string? InstallFolder,
    uint? BuildId,
    IReadOnlyList<SteamAppDepot> Depots)
{
    /// <summary>
    /// Gets the name of the cover's file, checked with <see cref="Covers.CoverFile.IsName"/>, or null when the app's
    /// information names none.
    /// </summary>
    public string? Cover { get; init; }
}
