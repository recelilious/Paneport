// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Covers;
using Paneport.Core.Library;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// One title as a row of the shelf and of the search (<c>docs/design/native-pages.md</c> section 4). The
/// object stays for as long as the title does, and only what changed raises an event.
/// </summary>
public sealed partial class ShelfRowViewModel : ObservableObject
{
    private readonly ShelfCatalog _catalog;
    private SteamTitle? _steam;
    private bool _finishing;
    private bool _written;
    private DownloadWait _waitsFor;
    private LastUse _use;
    private DateOnly _today;
    private string? _searchName;
    private int _coverRound;
    private bool _waits;

    internal ShelfRowViewModel(ShelfCatalog catalog, TitleId id)
    {
        _catalog = catalog;
        Id = id;
        IdText = id.ToString();
        Colors = CoverColors.For(id);
    }

    /// <summary>Gets the title's identity.</summary>
    public TitleId Id { get; }

    /// <summary>Gets whether a session of the title was started on this device before.</summary>
    internal bool WasPlayed => _use.Played is not null;

    /// <summary>Gets the title's name.</summary>
    [ObservableProperty]
    public partial string Name { get; private set; } = string.Empty;

    /// <summary>Gets the grey line under the name, which may be empty.</summary>
    [ObservableProperty]
    public partial string Line { get; private set; } = string.Empty;

    /// <summary>Gets the line under a cover, which has less room: <see cref="Line"/> without where the title is from.</summary>
    [ObservableProperty]
    public partial string ShortLine { get; private set; } = string.Empty;

    /// <summary>Gets what the button does.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAction))]
    public partial ShelfAction Action { get; private set; }

    /// <summary>Gets whether the row has a button.</summary>
    public bool HasAction => Action != ShelfAction.None;

    /// <summary>Gets the button's text, the percentage for <see cref="ShelfAction.ShowDownload"/>, or an empty text.</summary>
    [ObservableProperty]
    public partial string ActionText { get; private set; } = string.Empty;

    /// <summary>Gets what a screen reader says for the button, or an empty text.</summary>
    [ObservableProperty]
    public partial string ActionLabel { get; private set; } = string.Empty;

    /// <summary>Gets the part of a download that is written, from 0 to 1; 0 without a download.</summary>
    [ObservableProperty]
    public partial double Progress { get; private set; }

    /// <summary>Gets the character of the cover.</summary>
    [ObservableProperty]
    public partial string CoverInitial { get; private set; } = string.Empty;

    /// <summary>Gets the title's own cover, or null where only the plain one can show.</summary>
    [ObservableProperty]
    public partial TitleCover? Cover { get; private set; }

    /// <summary>Gets the colours of the cover.</summary>
    public CoverColors Colors { get; }

    // What the pages filter and order by; the button and the line say the rest.
    internal string IdText { get; }

    // The name as the search compares it, made when it is first searched.
    internal string SearchName => _searchName ??= SearchWords.Fold(Name);

    internal Title? Local { get; private set; }

    // The check program, which stands after the player's own programs.
    internal bool IsBuiltIn => Local is { IsBuiltIn: true };

    internal bool OnDevice { get; private set; }

    internal bool IsOther { get; private set; }

    // Whether an update is known and not started, also while a tap on it waits for Steam.
    internal bool OffersUpdate { get; private set; }

    internal DateTimeOffset? LastUsed => _use.Latest;

    // The place among the downloads of a title that is not on the phone, which orders the second group.
    internal int Place { get; private set; } = int.MaxValue;

    internal long Pass { get; private set; }

    // Notes that a reading listed the title; 0 when it had already, else 1.
    internal int Mark(long pass)
    {
        if (Pass == pass)
        {
            return 0;
        }

        Pass = pass;
        return 1;
    }

    internal static bool IsOnDevice(SteamTitle title) =>
        title.IsInstalled || title.Install.Status is InstallStatus.Installed or InstallStatus.UpdatePending;

    // Shows a newer state of a Steam title. True when the pages have to order or filter again.
    internal bool Show(SteamTitle title, SteamDownload? download, int place, LastUse use, DateOnly today)
    {
        var finishing = download?.IsFinishing == true;
        var written = download is { WrittenBytes: > 0 } || title.Install.DownloadProgress > 0;
        var waitsFor = download?.WaitsFor ?? DownloadWait.None;
        var onDevice = IsOnDevice(title);
        place = onDevice ? int.MaxValue : place;
        var coverRound = _catalog.CoverRound;
        var waits = _catalog.WaitsForSteam(title.AppId);
        if (ReferenceEquals(title, _steam) && finishing == _finishing && written == _written && waitsFor == _waitsFor
            && place == Place && use == _use && today == _today && coverRound == _coverRound && waits == _waits)
        {
            return false;
        }

        var name = string.IsNullOrWhiteSpace(title.Name) ? LibraryTexts.SteamApp(title.AppId) : title.Name;
        var isOther = LibraryViewModel.IsOtherType(title.Type);
        var moved = !string.Equals(name, Name, StringComparison.Ordinal) || onDevice != OnDevice || isOther != IsOther
            || use.Latest != _use.Latest || place != Place;
        _steam = title;
        _finishing = finishing;
        _written = written;
        _waitsFor = waitsFor;
        _use = use;
        _today = today;
        OnDevice = onDevice;
        IsOther = isOther;
        Place = place;
        _coverRound = coverRound;
        _waits = waits;
        Rename(name);
        Cover = _catalog.CoverOf(title);

        var progress = title.Install.DownloadProgress ?? 0;
        Progress = progress;
        if (finishing)
        {
            Offer(DownloadTexts.CheckingFiles, ShelfAction.None);
            return moved;
        }

        var percent = LibraryText.Percent(progress);
        switch (title.Install.Status)
        {
            case InstallStatus.NotInstalled when title.InstallProblem is { Length: > 0 } problem:
                Offer(problem, ShelfAction.None);
                break;
            case InstallStatus.NotInstalled:
                Offer(title.Size is { } size ? LibraryText.Size(size) : string.Empty, ShelfAction.Download);
                break;
            case InstallStatus.Downloading or InstallStatus.Queued when waitsFor != DownloadWait.None:
                Offer(
                    download!.Note ?? string.Empty,
                    waitsFor switch
                    {
                        DownloadWait.SignIn => ShelfAction.SignIn,
                        DownloadWait.NewTry => ShelfAction.Retry,
                        _ => written ? ShelfAction.ShowDownload : ShelfAction.None,
                    },
                    percent);
                break;
            case InstallStatus.Downloading:
                Offer(onDevice ? ShelfTexts.Updating : DownloadTexts.Downloading, ShelfAction.ShowDownload, percent);
                break;
            case InstallStatus.Queued:
                Offer(TitleTexts.Queued, written ? ShelfAction.ShowDownload : ShelfAction.None, percent);
                break;
            case InstallStatus.Paused:
                Offer(TitleTexts.Paused(percent), ShelfAction.Resume);
                break;
            case InstallStatus.Failed:
                Offer(onDevice ? TitleTexts.UpdateFailed : TitleTexts.DownloadFailed, ShelfAction.Retry);
                break;
            case InstallStatus.Installed when !title.IsUpdatePending:
                Offer(PlayedLine(), ShelfAction.Start);
                break;
            default:
                Offer(ShelfTexts.UpdateAvailable, ShelfAction.Update);
                break;
        }

        return moved;
    }

    // Shows a newer state of an added program.
    internal bool Show(Title title, LastUse use, DateOnly today)
    {
        if (title == Local && use == _use && today == _today)
        {
            return false;
        }

        var moved = !string.Equals(title.Name, Name, StringComparison.Ordinal) || !OnDevice || use.Latest != _use.Latest;
        Local = title;
        _use = use;
        _today = today;
        OnDevice = true;
        Rename(title.Name);

        var gone = title.InstallState.Status == InstallStatus.NotInstalled;
        var line = gone ? ShelfTexts.FilesMissing : title.IsBuiltIn ? GameCheckTexts.ComesWithPaneport : PlayedLine();
        Offer(line, gone ? ShelfAction.None : ShelfAction.Start);
        return moved;
    }

    // Days are those of the phone's calendar.
    private string PlayedLine()
    {
        if (_use.Played is not { } played)
        {
            return ShelfTexts.NotPlayedYet;
        }

        var day = _catalog.DayOf(played);
        return (_today.DayNumber - day.DayNumber) switch
        {
            <= 0 => ShelfTexts.PlayedToday,
            1 => ShelfTexts.PlayedYesterday,
            <= 6 => ShelfTexts.PlayedOnWeekday(day.DayOfWeek),
            _ when day.Year == _today.Year => ShelfTexts.PlayedOnDate(day.Day, day.Month),
            _ => ShelfTexts.PlayedOnDateOfYear(day.Day, day.Month, day.Year),
        };
    }

    private void Rename(string name)
    {
        if (string.Equals(name, Name, StringComparison.Ordinal) && CoverInitial.Length > 0)
        {
            return;
        }

        Name = name;
        CoverInitial = CoverColors.InitialOf(name);
        _searchName = null;
    }

    private void Offer(string line, ShelfAction action, int percent = 0)
    {
        OffersUpdate = action == ShelfAction.Update;
        if (_waits && action is ShelfAction.Download or ShelfAction.Update or ShelfAction.Resume or ShelfAction.Retry
            or ShelfAction.SignIn)
        {
            (line, action) = (LibraryTexts.ConnectingToSteam, ShelfAction.None);
        }

        Line = Local is { IsBuiltIn: false } ? ShelfTexts.AddedLine(line) : line;
        ShortLine = line;
        Action = action;
        (ActionText, ActionLabel) = action switch
        {
            ShelfAction.Start => (ShelfTexts.Start, ShelfTexts.StartOf(Name)),
            ShelfAction.Update => (ShelfTexts.Update, ShelfTexts.UpdateOf(Name)),
            ShelfAction.Download => (ShelfTexts.Download, ShelfTexts.DownloadOf(Name)),
            ShelfAction.Resume => (ShelfTexts.Resume, ShelfTexts.ResumeOf(Name)),
            ShelfAction.Retry => (ShelfTexts.TryAgain, ShelfTexts.TryAgainOf(Name)),
            ShelfAction.SignIn => (SignInTexts.SignIn, DownloadTexts.SignInFor(Name)),
            ShelfAction.ShowDownload => (string.Create(CultureInfo.InvariantCulture, $"{percent}%"), ShelfTexts.PercentOf(Name, percent)),
            _ => (string.Empty, string.Empty),
        };
    }

    // A tap on the row.
    [RelayCommand]
    private Task OpenAsync(CancellationToken cancellationToken) => _catalog.OpenAsync(this, cancellationToken);

    // A tap on the button. It does what the button says now.
    [RelayCommand]
    private Task RunAsync(CancellationToken cancellationToken) => _catalog.RunAsync(this, cancellationToken);
}
