// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Paneport.Core.ViewModels;

/// <summary>
/// One record of the Diagnostics page's "Crash record" section: a line that introduces it, its
/// summary and its rows (docs/design/managed-exception-record.md section 9).
/// </summary>
/// <remarks>
/// A managed exception record can show all its frames on request. The other records never change.
/// </remarks>
public sealed partial class CrashRecordPart : ObservableObject
{
    private readonly IReadOnlyList<DiagnosticsRow> _rows;
    private readonly IReadOnlyList<DiagnosticsRow>? _rowsWithAllFrames;

    /// <summary>Creates a part that never changes.</summary>
    /// <param name="introduction">The line above the part, or null for the first part.</param>
    /// <param name="summary">The part's sentence, or an empty text for none.</param>
    /// <param name="rows">The part's rows.</param>
    public CrashRecordPart(string? introduction, string summary, IReadOnlyList<DiagnosticsRow> rows)
        : this(introduction, summary, rows, null)
    {
    }

    /// <summary>Creates a part that can show all of a managed record's frames.</summary>
    /// <param name="introduction">The line above the part, or null for the first part.</param>
    /// <param name="summary">The part's sentence, or an empty text for none.</param>
    /// <param name="rows">The part's rows, with the first frames only.</param>
    /// <param name="rowsWithAllFrames">The same rows, with every frame of the record, or null when there is nothing more to show.</param>
    public CrashRecordPart(
        string? introduction,
        string summary,
        IReadOnlyList<DiagnosticsRow> rows,
        IReadOnlyList<DiagnosticsRow>? rowsWithAllFrames)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(rows);
        Introduction = introduction;
        Summary = summary;
        _rows = rows;
        _rowsWithAllFrames = rowsWithAllFrames;
    }

    /// <summary>Gets the line above the part, or null when the part is the first one.</summary>
    public string? Introduction { get; }

    /// <summary>Gets the sentence about the record; empty when the introduction says it all.</summary>
    public string Summary { get; }

    /// <summary>Gets the rows of the record; the managed record's Frames row follows <see cref="ShowsAllFrames"/>.</summary>
    public IReadOnlyList<DiagnosticsRow> Rows => ShowsAllFrames && _rowsWithAllFrames is { } all ? all : _rows;

    /// <summary>Gets whether the part has an introduction.</summary>
    public bool HasIntroduction => Introduction is not null;

    /// <summary>Gets whether the part has a summary.</summary>
    public bool HasSummary => Summary.Length > 0;

    /// <summary>Gets whether the rows show every frame of the record.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Rows), nameof(CanShowAllFrames))]
    [NotifyCanExecuteChangedFor(nameof(ShowAllFramesCommand))]
    public partial bool ShowsAllFrames { get; private set; }

    /// <summary>Gets whether there are frames that the rows do not show yet.</summary>
    public bool CanShowAllFrames => _rowsWithAllFrames is not null && !ShowsAllFrames;

    /// <summary>Shows every frame of the record.</summary>
    [RelayCommand(CanExecute = nameof(CanShowAllFrames))]
    private void ShowAllFrames() => ShowsAllFrames = true;
}
