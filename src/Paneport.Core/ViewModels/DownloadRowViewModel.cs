// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Library;

namespace Paneport.Core.ViewModels;

/// <summary>
/// One download on the Downloads page. The page keeps the object for as long as the download
/// exists and shows each newer state through it.
/// </summary>
public sealed partial class DownloadRowViewModel : ObservableObject
{
    private readonly DownloadsViewModel _owner;
    private readonly SteamLibraryServices _steam;
    private long _writtenBytes;
    private bool _isUpdate;

    internal DownloadRowViewModel(DownloadsViewModel owner, uint appId, SteamLibraryServices steam)
    {
        _owner = owner;
        _steam = steam;
        AppId = appId;
    }

    /// <summary>Gets the title's app ID.</summary>
    public uint AppId { get; }

    /// <summary>Gets the title's name.</summary>
    [ObservableProperty]
    public partial string Name { get; private set; } = string.Empty;

    /// <summary>Gets "Update" when the download updates an installed title, otherwise an empty text.</summary>
    [ObservableProperty]
    public partial string KindText { get; private set; } = string.Empty;

    /// <summary>Gets the state in a word: Downloading, Waiting in the queue, Paused or Failed.</summary>
    [ObservableProperty]
    public partial string StateText { get; private set; } = string.Empty;

    /// <summary>Gets the part that is written, from 0 to 1.</summary>
    [ObservableProperty]
    public partial double Progress { get; private set; }

    /// <summary>Gets the bytes written and the total, with the speed while it downloads.</summary>
    [ObservableProperty]
    public partial string ProgressText { get; private set; } = string.Empty;

    /// <summary>Gets what the download does when it does not fetch, such as waiting for Steam; or an empty text.</summary>
    [ObservableProperty]
    public partial string NoteText { get; private set; } = string.Empty;

    /// <summary>Gets why the download stopped, or an empty text.</summary>
    [ObservableProperty]
    public partial string FailureText { get; private set; } = string.Empty;

    /// <summary>Gets "Checking the files" while the download is finishing, or an empty text.</summary>
    [ObservableProperty]
    public partial string FinishingText { get; private set; } = string.Empty;

    /// <summary>Gets what the latest refused or failed request says, or an empty text.</summary>
    [ObservableProperty]
    public partial string AnswerText { get; private set; } = string.Empty;

    /// <summary>Gets whether the Pause button shows.</summary>
    [ObservableProperty]
    public partial bool CanPause { get; private set; }

    /// <summary>Gets whether the Resume button shows.</summary>
    [ObservableProperty]
    public partial bool CanResume { get; private set; }

    /// <summary>Gets whether the Download next button shows.</summary>
    [ObservableProperty]
    public partial bool CanMoveToFront { get; private set; }

    /// <summary>Gets whether the Cancel button shows.</summary>
    [ObservableProperty]
    public partial bool CanCancel { get; private set; }

    /// <summary>Gets whether the row waits for the user to confirm the cancel.</summary>
    [ObservableProperty]
    public partial bool ConfirmsCancel { get; private set; }

    /// <summary>Gets whether the row shows the buttons, which it does not while it asks to confirm the cancel.</summary>
    public bool ShowsButtons => !ConfirmsCancel;

    /// <summary>Gets what the cancel question says.</summary>
    [ObservableProperty]
    public partial string CancelQuestion { get; private set; } = string.Empty;

    // Shows a newer state of the download. The queue index is the place among the queued ones, or -1.
    internal void Update(SteamDownload download, int queueIndex)
    {
        _writtenBytes = download.WrittenBytes;
        _isUpdate = download.IsUpdate;
        Name = download.Name;
        KindText = download.IsUpdate ? "Update" : string.Empty;
        StateText = download.Status switch
        {
            InstallStatus.Queued => "Waiting in the queue",
            InstallStatus.Downloading => "Downloading",
            InstallStatus.Paused => "Paused",
            InstallStatus.Failed => "Failed",
            _ => string.Empty,
        };
        Progress = download.Progress;
        FinishingText = download.IsFinishing ? "Checking the files" : string.Empty;
        if (download.IsFinishing)
        {
            ProgressText = string.Empty;
        }
        else
        {
            ProgressText = SteamTitleTexts.Progress(download);
        }

        var failed = download.Status == InstallStatus.Failed;
        NoteText = failed ? string.Empty : download.Note ?? string.Empty;
        FailureText = failed ? download.Note ?? "The download stopped." : string.Empty;
        CanPause = download.Status is InstallStatus.Queued or InstallStatus.Downloading && !download.IsFinishing;
        CanResume = download.Status is InstallStatus.Paused or InstallStatus.Failed;
        CanMoveToFront = download.Status == InstallStatus.Queued && queueIndex > 0;
        CanCancel = !download.IsFinishing;
        if (!CanCancel)
        {
            SetConfirmsCancel(false);
        }
    }

    [RelayCommand]
    private async Task PauseAsync() => AnswerText = await _owner.RunAsync("Pausing", library => library.PauseAsync(AppId));

    [RelayCommand]
    private async Task ResumeAsync() => AnswerText = await _owner.ResumeAsync(AppId) ?? string.Empty;

    [RelayCommand]
    private async Task MoveToFrontAsync() => AnswerText = await _owner.RunAsync("Moving a download", library => library.MoveToFrontAsync(AppId));

    // The first button. It asks when something was written, and a second tap on it only asks again.
    [RelayCommand]
    private async Task AskCancelAsync()
    {
        if (_writtenBytes > 0)
        {
            CancelQuestion = SteamTitleTexts.CancelQuestion(_writtenBytes, _isUpdate);
            SetConfirmsCancel(true);
            return;
        }

        await CancelNowAsync();
    }

    // The question's own button.
    [RelayCommand]
    private Task CancelAsync() => ConfirmsCancel ? CancelNowAsync() : Task.CompletedTask;

    private async Task CancelNowAsync()
    {
        SetConfirmsCancel(false);
        AnswerText = await _owner.RunAsync("Cancelling", library => library.CancelAsync(AppId));
    }

    [RelayCommand]
    private void KeepDownload() => SetConfirmsCancel(false);

    [RelayCommand]
    private Task OpenTitleAsync() => _owner.OpenTitleAsync(AppId, Name.Length > 0 ? Name : "Steam app");

    private void SetConfirmsCancel(bool value)
    {
        ConfirmsCancel = value;
        OnPropertyChanged(nameof(ShowsButtons));
    }
}
