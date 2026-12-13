// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Globalization;
using Paneport.Core.Library;

namespace Paneport.Core.ViewModels;

/// <summary>
/// A title as the shell shows it: its name, identity, install state and launch path as text.
/// </summary>
public sealed class TitleViewModel
{
    /// <summary>Wraps a title.</summary>
    /// <param name="title">The title to show.</param>
    public TitleViewModel(Title title)
    {
        ArgumentNullException.ThrowIfNull(title);
        Title = title;
    }

    /// <summary>Gets the title.</summary>
    public Title Title { get; }

    /// <summary>Gets the title's display name.</summary>
    public string Name => Title.Name;

    /// <summary>Gets the title's identity, such as <c>steam-480</c> or <c>local-my-game</c>.</summary>
    public string Identity => Title.Id.ToString();

    /// <summary>Gets where the title comes from, such as <c>Steam app 480</c>.</summary>
    public string SourceText => Title.Id.Source switch
    {
        TitleSource.Steam => string.Create(CultureInfo.InvariantCulture, $"Steam app {Title.Id.SteamAppId}"),
        TitleSource.Local => "Brought in without Steam",
        _ => throw new UnreachableException(),
    };

    /// <summary>Gets the install state, such as <c>Installed</c>, <c>Downloading, 42%</c> or <c>Paused, 40%</c>.</summary>
    public string InstallStateText => Title.InstallState.Status switch
    {
        InstallStatus.NotInstalled => "Not installed",
        InstallStatus.Queued => "Queued",
        InstallStatus.Downloading => string.Create(
            CultureInfo.InvariantCulture,
            $"Downloading, {DownloadPercent(Title.InstallState.DownloadProgress.GetValueOrDefault())}%"),
        InstallStatus.Paused => string.Create(
            CultureInfo.InvariantCulture,
            $"Paused, {DownloadPercent(Title.InstallState.DownloadProgress.GetValueOrDefault())}%"),
        InstallStatus.Failed => "Download failed",
        InstallStatus.Installed => "Installed",
        InstallStatus.UpdatePending => "Update pending",
        _ => throw new UnreachableException(),
    };

    /// <summary>Gets the launch path: <c>Direct</c>, <c>Dock</c> or <c>Not classified yet</c>.</summary>
    public string LaunchPathText => Title.LaunchPath switch
    {
        _ when Title.Refused => "Cannot start",
        LaunchPath.Unclassified => "Not classified yet",
        LaunchPath.Direct => "Direct",
        LaunchPath.Dock => "Dock",
        _ => throw new UnreachableException(),
    };

    /// <summary>Gets one sentence on what the launch path means.</summary>
    public string LaunchPathDescription => Title.LaunchPath switch
    {
        _ when Title.Refused => "Paneport does not start this title. The reason is shown below.",
        LaunchPath.Unclassified => "Paneport classifies the title before its first launch.",
        LaunchPath.Direct => "The game's program starts directly in the Wine session.",
        LaunchPath.Dock => "The Dock host starts first and launches the game through the Steam client.",
        _ => throw new UnreachableException(),
    };

    // Rounding to six decimals first removes the binary error of the product, which is
    // 28.999999999999996 for 0.29. Rounding down then gives the whole percentage, and a download
    // that has not finished never shows 100%.
    private static int DownloadPercent(double progress)
    {
        var percent = (int)Math.Floor(Math.Round(progress * 100, 6));
        return progress < 1 && percent >= 100 ? 99 : percent;
    }
}
