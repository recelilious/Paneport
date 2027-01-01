// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Covers;
using Paneport.Core.Library;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The strip above the tab bar, which shows one download (<c>docs/design/native-pages.md</c> section 3):
/// the one that runs, or else the first that waits, is paused or failed.
/// </summary>
public sealed partial class DownloadStripViewModel : ObservableObject
{
    private readonly SteamLibraryServices? _steam;
    private readonly SteamFollower? _follower;
    private readonly Action _showDownloads;
    private bool _shown;

    internal DownloadStripViewModel(SteamLibraryServices? steam, Action showDownloads)
    {
        _steam = steam;
        _showDownloads = showDownloads;
        if (steam is not null)
        {
            _follower = new SteamFollower(steam.Dispatcher, Refresh);
        }
    }

    /// <summary>Gets whether there is a strip at all.</summary>
    [ObservableProperty]
    public partial bool HasDownload { get; private set; }

    /// <summary>Gets the app ID of the download that the strip shows, or 0 without one.</summary>
    [ObservableProperty]
    public partial uint AppId { get; private set; }

    /// <summary>Gets the title's name.</summary>
    [ObservableProperty]
    public partial string Name { get; private set; } = string.Empty;

    /// <summary>Gets the time left, or what the download does instead.</summary>
    [ObservableProperty]
    public partial string Line { get; private set; } = string.Empty;

    /// <summary>Gets the percentage, such as <c>40%</c>.</summary>
    [ObservableProperty]
    public partial string PercentText { get; private set; } = string.Empty;

    /// <summary>Gets the part that is written, from 0 to 1.</summary>
    [ObservableProperty]
    public partial double Progress { get; private set; }

    /// <summary>Gets the character of the cover.</summary>
    [ObservableProperty]
    public partial string CoverInitial { get; private set; } = string.Empty;

    /// <summary>Gets the title's own cover, or null where only the plain one can show.</summary>
    [ObservableProperty]
    public partial TitleCover? Cover { get; private set; }

    /// <summary>Gets the colours of the cover, or null without a download.</summary>
    [ObservableProperty]
    public partial CoverColors? Colors { get; private set; }

    /// <summary>Gets what a screen reader says for the strip.</summary>
    [ObservableProperty]
    public partial string Label { get; private set; } = string.Empty;

    // The frame shows the strip with the library tab; a hidden strip follows nothing.
    internal void Show()
    {
        if (_shown || _steam is null || _follower is null)
        {
            return;
        }

        _shown = true;
        _follower.Activate();
        _steam.Library.Changed += _follower.Handler;
        Refresh();
    }

    internal void Hide()
    {
        if (!_shown || _steam is null || _follower is null)
        {
            return;
        }

        _shown = false;
        _follower.Deactivate();
        _steam.Library.Changed -= _follower.Handler;
    }

    // A tap on the strip.
    [RelayCommand]
    private void Open() => _showDownloads();

    private void Refresh()
    {
        var downloads = _steam!.Library.State.Downloads;
        var shown = First(downloads, InstallStatus.Downloading) ?? First(downloads, InstallStatus.Queued)
            ?? First(downloads, InstallStatus.Paused) ?? First(downloads, InstallStatus.Failed);
        if (shown is null)
        {
            HasDownload = false;
            AppId = 0;
            Name = Line = PercentText = CoverInitial = Label = string.Empty;
            Progress = 0;
            Colors = null;
            Cover = null;
            return;
        }

        var percent = LibraryText.Percent(shown.Progress);
        AppId = shown.AppId;
        Name = string.IsNullOrWhiteSpace(shown.Name) ? LibraryTexts.SteamApp(shown.AppId) : shown.Name;
        Line = shown.IsFinishing ? DownloadTexts.CheckingFiles : shown.Status switch
        {
            _ when shown.WaitsFor != DownloadWait.None => shown.Note ?? string.Empty,
            InstallStatus.Downloading => DownloadRules.TimeLeft(shown)
                ?? (shown.IsUpdate ? ShelfTexts.Updating : DownloadTexts.Downloading),
            InstallStatus.Queued => TitleTexts.Queued,
            InstallStatus.Paused => DownloadTexts.Paused,
            _ => shown.IsUpdate ? TitleTexts.UpdateFailed : TitleTexts.DownloadFailed,
        };
        PercentText = string.Create(CultureInfo.InvariantCulture, $"{percent}%");
        Progress = shown.Progress;
        CoverInitial = CoverColors.InitialOf(Name);
        Colors = CoverColors.For(TitleId.Steam(shown.AppId));
        Label = ShelfTexts.PercentOf(Name, percent);
        Cover = CoverOf(shown.AppId);

        // Last, so that a strip that comes up already says what it shows.
        HasDownload = true;
    }

    private TitleCover? CoverOf(uint appId) =>
        _steam!.Covers?.Of(appId, _steam.Library.State.Titles.FirstOrDefault(title => title.AppId == appId)?.Cover);

    private static SteamDownload? First(IReadOnlyList<SteamDownload> downloads, InstallStatus status) =>
        downloads.FirstOrDefault(download => download.Status == status);
}
