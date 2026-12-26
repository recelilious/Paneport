// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>Questions with their answers, opened from Settings and from the first start.</summary>
public sealed class HelpPageViewModel : RowsPageViewModel
{
    private readonly GameServices? _games;
    private readonly PlainRowViewModel? _report;
    private readonly IReadOnlyList<RowGroup> _questions;

    internal HelpPageViewModel(ILog log, GameServices? games = null)
        : base(log)
    {
        _questions =
        [
            Entry("helpers", HelpTexts.HelpersQuestion, HelpTexts.HelpersAnswer),
            Entry("preparation", HelpTexts.PreparationQuestion, HelpTexts.PreparationAnswer),
            Entry("closed", HelpTexts.ClosedQuestion, HelpTexts.ClosedAnswer),
            Entry("saves", HelpTexts.SavesQuestion, HelpTexts.SavesAnswer),
        ];
        if (games is not null)
        {
            _games = games;
            _report = new(HelpTexts.SendReport, RowKind.Button, new AsyncRelayCommand(ReportAsync))
            {
                Detail = HelpTexts.ReportLeavesOut,
            };
        }

        ShowRows(string.Empty);
    }

    /// <inheritdoc/>
    public override string Header => HelpTexts.Header;

    // What became of the report stands under its row.
    private void ShowRows(string became) => Show(
        _report is null ? _questions : [.. _questions, new("report", string.Empty, [_report], became)]);

    private async Task ReportAsync(CancellationToken cancellationToken)
    {
        ShowRows(string.Empty);
        _report!.IsBusy = true;
        try
        {
            ShowRows(await _games!.ShareLatestRecordAsync(cancellationToken));
        }
        finally
        {
            _report.IsBusy = false;
        }
    }

    private static RowGroup Entry(string key, string question, string answer) =>
        new(key, string.Empty, [new PlainRowViewModel(question, RowKind.Fact) { Detail = answer }]);
}
