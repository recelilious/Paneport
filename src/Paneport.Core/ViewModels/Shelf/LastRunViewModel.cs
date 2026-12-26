// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Diagnostics;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>The shelf's line about a last run that did not end well.</summary>
public sealed partial class LastRunViewModel : ObservableObject
{
    private readonly GameServices _games;

    internal LastRunViewModel(string text, GameServices games, Action dismiss)
    {
        _games = games;
        Text = text;
        Report = new(HelpTexts.SendReport, new AsyncRelayCommand(ReportAsync));
        Dismiss = new(LastRunTexts.Dismiss, new RelayCommand(dismiss));
    }

    /// <summary>Gets what the line says.</summary>
    [ObservableProperty]
    public partial string Text { get; private set; }

    /// <summary>Gets the button that shares the last session's record; <see cref="Text"/> then says what became of it.</summary>
    public ShelfMenuItem Report { get; }

    /// <summary>Gets the cross that takes the line away.</summary>
    public ShelfMenuItem Dismiss { get; }

    // What the last run left to tell of, for this line and for the old library page: a crash of Paneport comes
    // first, then a session that was cut off.
    internal static async Task LookAsync(
        SessionRecordStore? records,
        CrashRecordStore? crashes,
        Action crashed,
        Action<UnfinishedSession> cutOff,
        CancellationToken cancellationToken)
    {
        // The look counts as the word on that session also when the crash record tells of its end.
        var unfinished = records is null ? null : await records.TakeUnfinishedAsync(cancellationToken);
        if (crashes is { NoticeDue: true })
        {
            crashed();
            await crashes.MarkNoticedAsync(cancellationToken);
        }
        else if (unfinished is not null)
        {
            cutOff(unfinished);
        }
    }

    // The memory is named as the likely cause only where the last reading was at 90 % of the limit or more.
    internal static string TextOf(UnfinishedSession session) => UiLanguage.Sentences(
        LastRunTexts.CutOff,
        session is { FootprintMiB: { } footprint, LimitMiB: { } limit } && footprint * 10 >= limit * 9
            ? LastRunTexts.MemoryRanOut
            : string.Empty);

    private async Task ReportAsync(CancellationToken cancellationToken) =>
        Text = await _games.ShareLatestRecordAsync(cancellationToken);
}
