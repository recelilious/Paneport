// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>A page whose rows stand in groups, such as Settings (<c>docs/design/native-pages.md</c> section 14).</summary>
public abstract partial class RowsPageViewModel : PageViewModel, IQuestionSource
{
    private protected RowsPageViewModel(ILog log)
        : base(log)
    {
    }

    /// <summary>Gets the groups in order. The list is replaced only when a group, its rows or its texts change.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<RowGroup> Groups { get; private set; } = [];

    /// <inheritdoc/>
    [ObservableProperty]
    public partial TitleQuestion? Question { get; private set; }

    // What a row says changes in the row itself, which its cell follows.
    private protected void Show(IReadOnlyList<RowGroup> groups, TitleQuestion? question = null)
    {
        if (groups.Count != Groups.Count || !groups.Zip(Groups).All(pair => pair.First.Shows(pair.Second)))
        {
            Groups = groups;
        }

        if (question is null || Question is null || question.Title != Question.Title)
        {
            Question = question;
        }
    }
}
