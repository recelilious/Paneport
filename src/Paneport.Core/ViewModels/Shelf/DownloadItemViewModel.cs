// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Covers;
using Paneport.Core.Library;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// One download, or one update that is known, as a row of the Downloads page. The object stays for as long
/// as the page lists its title, and only what changed raises an event.
/// </summary>
public sealed partial class DownloadItemViewModel : ObservableObject
{
    private readonly DownloadsPageViewModel _page;
    private readonly IAsyncRelayCommand _pause;
    private readonly IAsyncRelayCommand _moveToFront;
    private readonly IAsyncRelayCommand _cancel;

    internal DownloadItemViewModel(DownloadsPageViewModel page, uint appId)
    {
        _page = page;
        AppId = appId;
        Colors = CoverColors.For(TitleId.Steam(appId));
        _pause = new AsyncRelayCommand(() => _page.PauseAsync(AppId));
        _moveToFront = new AsyncRelayCommand(() => _page.MoveToFrontAsync(AppId));
        _cancel = new AsyncRelayCommand(() => _page.CancelAsync(this));
    }

    /// <summary>Gets the title's app ID.</summary>
    public uint AppId { get; }

    /// <summary>Gets the title's name.</summary>
    [ObservableProperty]
    public partial string Name { get; private set; } = string.Empty;

    /// <summary>Gets the grey line under the name.</summary>
    [ObservableProperty]
    public partial string Line { get; private set; } = string.Empty;

    /// <summary>Gets whether the bar with the two texts below it shows.</summary>
    [ObservableProperty]
    public partial bool ShowsProgress { get; private set; }

    /// <summary>Gets the part that is written, from 0 to 1; 0 without a bar.</summary>
    [ObservableProperty]
    public partial double Progress { get; private set; }

    /// <summary>Gets the text at the start under the bar, or an empty text.</summary>
    [ObservableProperty]
    public partial string AmountText { get; private set; } = string.Empty;

    /// <summary>Gets the percentage at the end under the bar, such as <c>40%</c>, or an empty text.</summary>
    [ObservableProperty]
    public partial string PercentText { get; private set; } = string.Empty;

    /// <summary>Gets what the button at the end of the row does.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAction))]
    public partial ShelfAction Action { get; private set; }

    /// <summary>Gets whether the row has a button.</summary>
    public bool HasAction => Action != ShelfAction.None;

    /// <summary>Gets the button's text, or an empty text.</summary>
    [ObservableProperty]
    public partial string ActionText { get; private set; } = string.Empty;

    /// <summary>Gets what a screen reader says for the button, or an empty text.</summary>
    [ObservableProperty]
    public partial string ActionLabel { get; private set; } = string.Empty;

    /// <summary>Gets the entries of the long press and the swipe, the one that cancels last.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ShelfMenuItem> Menu { get; private set; } = [];

    /// <summary>Gets the character of the cover.</summary>
    [ObservableProperty]
    public partial string CoverInitial { get; private set; } = string.Empty;

    /// <summary>Gets the title's own cover, or null where only the plain one can show.</summary>
    [ObservableProperty]
    public partial TitleCover? Cover { get; private set; }

    /// <summary>Gets the colours of the cover.</summary>
    public CoverColors Colors { get; }

    // Null for an update that is only known.
    internal SteamDownload? Download { get; private set; }

    // Shows a newer state of the download. The queue index is the place among the queued ones, or -1.
    internal void Show(SteamDownload download, int queueIndex)
    {
        Download = download;
        Cover = _page.CoverOf(AppId);
        Rename(string.IsNullOrWhiteSpace(download.Name) ? LibraryTexts.SteamApp(download.AppId) : download.Name);

        var total = download.TotalBytes;
        var bar = download.Status == InstallStatus.Downloading && !download.IsFinishing && total is not null;
        Progress = bar ? download.Progress : 0;
        AmountText = !bar ? string.Empty
            : download.WrittenBytes <= 0 ? TitleTexts.ToDownload(LibraryText.Size(total!.Value))
            : TitleTexts.Written(LibraryText.Size(download.WrittenBytes), LibraryText.Size(total!.Value));
        PercentText = bar ? PercentOf(download) : string.Empty;
        ShowsProgress = bar;

        Line = LineOf(download);
        Offer(ActionOf(download));
        ShowMenu(download, queueIndex);
    }

    // Shows an update that is known and not started.
    internal void Show(ShelfRowViewModel update)
    {
        Download = null;
        Cover = update.Cover;
        Rename(update.Name);
        ShowsProgress = false;
        Progress = 0;
        AmountText = PercentText = string.Empty;
        Line = update.Line;
        Offer(update.Action);
        Menu = [];
    }

    // For one that waits, the button brings what it lacks where only the player can.
    private static ShelfAction ActionOf(SteamDownload download) => download switch
    {
        { IsFinishing: true } => ShelfAction.None,
        { WaitsFor: DownloadWait.SignIn } => ShelfAction.SignIn,
        { WaitsFor: DownloadWait.NewTry } or { Status: InstallStatus.Failed } => ShelfAction.Retry,
        { Status: InstallStatus.Downloading } => ShelfAction.Pause,
        { Status: InstallStatus.Paused } => ShelfAction.Resume,
        _ => ShelfAction.None,
    };

    private static string PercentOf(SteamDownload download) =>
        string.Create(CultureInfo.InvariantCulture, $"{LibraryText.Percent(download.Progress)}%");

    private static string LineOf(SteamDownload download)
    {
        if (download.IsFinishing)
        {
            return DownloadTexts.CheckingFiles;
        }

        var note = download.Note ?? string.Empty;
        switch (download.Status)
        {
            case InstallStatus.Downloading:
                if (note.Length > 0)
                {
                    return note;
                }

                if (download.TotalBytes is null)
                {
                    return TitleTexts.ReadingFileList;
                }

                return DownloadRules.TimeLeft(download) is { } left
                    ? ShelfTexts.Joined(left, LibraryText.Speed(download.BytesPerSecond))
                    : download.IsUpdate ? ShelfTexts.Updating : DownloadTexts.Downloading;
            case InstallStatus.Queued:
                if (note.Length > 0)
                {
                    // One that ran until the Wi-Fi went has no bar any more.
                    return download is { WaitsFor: DownloadWait.Wifi, WrittenBytes: > 0 }
                        ? ShelfTexts.Joined(note, PercentOf(download))
                        : note;
                }

                if (download.TotalBytes is not { } total)
                {
                    return TitleTexts.Queued;
                }

                return ShelfTexts.Joined(
                    TitleTexts.Queued, download.WrittenBytes > 0 ? PercentOf(download) : LibraryText.Size(total));
            case InstallStatus.Paused:
                var paused = TitleTexts.Paused(LibraryText.Percent(download.Progress));
                return note.Length > 0 ? ShelfTexts.Joined(paused, note) : paused;
            default:
                return note.Length > 0 ? note : DownloadTexts.Stopped;
        }
    }

    private void Rename(string name)
    {
        if (string.Equals(name, Name, StringComparison.Ordinal) && CoverInitial.Length > 0)
        {
            return;
        }

        Name = name;
        CoverInitial = CoverColors.InitialOf(name);
    }

    private void Offer(ShelfAction action)
    {
        Action = action;
        (ActionText, ActionLabel) = action switch
        {
            ShelfAction.Pause => (CommonTexts.Pause, DownloadTexts.PauseOf(Name)),
            ShelfAction.Resume => (ShelfTexts.Resume, ShelfTexts.ResumeOf(Name)),
            ShelfAction.Retry => (ShelfTexts.TryAgain, ShelfTexts.TryAgainOf(Name)),
            ShelfAction.Update => (ShelfTexts.Update, ShelfTexts.UpdateOf(Name)),
            ShelfAction.SignIn => (SignInTexts.SignIn, DownloadTexts.SignInFor(Name)),
            _ => (string.Empty, string.Empty),
        };
    }

    private void ShowMenu(SteamDownload download, int queueIndex)
    {
        List<ShelfMenuItem> menu = [];
        if (DownloadRules.CanMoveToFront(download, queueIndex))
        {
            menu.Add(new(DownloadTexts.DownloadNext, _moveToFront));
        }

        // A running download has the button for this, while it does not wait.
        if (Action != ShelfAction.Pause && DownloadRules.CanPause(download))
        {
            menu.Add(new(CommonTexts.Pause, _pause));
        }

        if (DownloadRules.CanCancel(download))
        {
            menu.Add(new(SteamTitleSide.CancelText(download), _cancel, IsDestructive: true));
        }

        if (!menu.Select(entry => entry.Text).SequenceEqual(Menu.Select(entry => entry.Text)))
        {
            Menu = menu;
        }
    }

    // A tap on the row.
    [RelayCommand]
    private Task OpenAsync(CancellationToken cancellationToken) => _page.OpenAsync(this, cancellationToken);

    // A tap on the button. It does what the button says now.
    [RelayCommand]
    private Task RunAsync() => _page.RunAsync(this);
}
