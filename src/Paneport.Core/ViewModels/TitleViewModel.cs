// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Library;

namespace Paneport.Core.ViewModels;

/// <summary>
/// A title as the shell shows it: its name, identity, install state and launch path as text. A row
/// of the Library page takes a newer state of the same title through <see cref="Update"/>, so that
/// the list keeps its place while a download makes progress.
/// </summary>
public sealed class TitleViewModel : ObservableObject
{
    private Title _title;
    private long? _size;

    /// <summary>Wraps a title.</summary>
    /// <param name="title">The title to show.</param>
    /// <param name="showsLaunchPath">Whether the row shows the launch path; the Steam list leaves it out until M7.2.</param>
    public TitleViewModel(Title title, bool showsLaunchPath = true)
    {
        ArgumentNullException.ThrowIfNull(title);
        _title = title;
        ShowsLaunchPath = showsLaunchPath;
    }

    /// <summary>Gets the title.</summary>
    public Title Title => _title;

    /// <summary>Gets whether the row shows the launch path.</summary>
    public bool ShowsLaunchPath { get; }

    /// <summary>Gets the title's display name.</summary>
    public string Name => Title.Name;

    /// <summary>Gets the title's identity, such as <c>steam-480</c> or <c>local-my-game</c>.</summary>
    public string Identity => Title.Id.ToString();

    /// <summary>Gets the size of the title's files as text, or an empty text when it is not known.</summary>
    public string SizeText => _size is { } size ? LibraryText.Size(size) : string.Empty;

    /// <summary>Gets whether the size is known.</summary>
    public bool HasSize => _size is not null;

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
            $"Downloading, {LibraryText.Percent(Title.InstallState.DownloadProgress.GetValueOrDefault())}%"),
        InstallStatus.Paused => string.Create(
            CultureInfo.InvariantCulture,
            $"Paused, {LibraryText.Percent(Title.InstallState.DownloadProgress.GetValueOrDefault())}%"),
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

    /// <summary>Shows a newer state of the same title, and tells the page what changed.</summary>
    /// <param name="title">The newer state, of the same identity.</param>
    /// <param name="size">The size of its files in bytes, or null when it is not known.</param>
    public void Update(Title title, long? size = null)
    {
        ArgumentNullException.ThrowIfNull(title);
        if (title == _title && size == _size)
        {
            return;
        }

        _title = title;
        _size = size;

        // An empty name tells a binding that every property may have changed.
        OnPropertyChanged(string.Empty);
    }
}
