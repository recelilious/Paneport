// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>Questions with their answers, opened from Settings and from the first start.</summary>
public sealed class HelpPageViewModel : RowsPageViewModel
{
    internal HelpPageViewModel(ILog log)
        : base(log) => Show(
    [
        Entry("helpers", HelpTexts.HelpersQuestion, HelpTexts.HelpersAnswer),
        Entry("preparation", HelpTexts.PreparationQuestion, HelpTexts.PreparationAnswer),
        Entry("closed", HelpTexts.ClosedQuestion, HelpTexts.ClosedAnswer),
        Entry("saves", HelpTexts.SavesQuestion, HelpTexts.SavesAnswer),
    ]);

    /// <inheritdoc/>
    public override string Header => HelpTexts.Header;

    private static RowGroup Entry(string key, string question, string answer) =>
        new(key, string.Empty, [new PlainRowViewModel(question, RowKind.Fact) { Detail = answer }]);
}
