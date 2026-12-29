// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using Paneport.Core.Covers;

namespace Paneport.Core.ViewModels.Shelf;

// All that the page of a title shows, as one of today's page models has it at this moment.
internal sealed record TitleState(TitleAction Action, string ActionText, bool CanAct)
{
    public string ActionLabel { get; init; } = ActionText;

    public bool IsBusy { get; init; }

    public double? Progress { get; init; }

    public string Line { get; init; } = string.Empty;

    public string SourceLine { get; init; } = string.Empty;

    public TitleCover? Cover { get; init; }

    public TitleRating? Rating { get; init; }

    public IReadOnlyList<IReadOnlyList<ShelfMenuItem>> Menu { get; init; } = [];

    public TitleQuestion? Question { get; init; }

    public bool HasSettings { get; init; }

    public bool OffersPrograms { get; init; }

    // The file that starts, or an empty text, and the menu that changes it.
    public string Program { get; init; } = string.Empty;

    public IReadOnlyList<IReadOnlyList<ShelfMenuItem>> ProgramMenu { get; init; } = [];

    public bool OffersDeclaration { get; init; }

    public bool IsDeclared { get; init; }

    // Whether the program and the declaration can be changed now.
    public bool CanChange { get; init; }

    public bool IsRemoved { get; init; }

    // What the page says of the title while the developer mode is on. A fact without a text is not known.
    public IReadOnlyList<TitleFact> Facts { get; init; } = [];
}

// A name with its text, which stands at the end of the row or, where it is a sentence, under the name.
internal readonly record struct TitleFact(string Name, string Text, bool IsSentence = false);

// Stands between the page of a title and the page model that keeps its rules.
internal abstract class TitleSide
{
    public abstract PageViewModel Model { get; }

    // Something that only this side holds changed. True when the switch has to be drawn again, because its
    // position did not become what the player moved it to.
    public event Action<bool>? Changed;

    // It runs inside the model's own updates, which are not re-entrant: it calls no command and changes nothing.
    public abstract TitleState Read();

    // A tap on the button, which the page passes on only while it can be tapped.
    public abstract Task ActAsync(CancellationToken cancellationToken);

    // What the page does by itself after its first load.
    public virtual Task CheckOnOpenAsync() => Task.CompletedTask;

    public virtual Task DeclareAsync(bool declared) => Task.CompletedTask;

    protected void RaiseChanged(bool redrawSwitch) => Changed?.Invoke(redrawSwitch);

    protected static string Lines(params ReadOnlySpan<string> lines)
    {
        var text = string.Empty;
        foreach (var line in lines)
        {
            if (line.Length > 0)
            {
                text = text.Length == 0 ? line : text + Environment.NewLine + line;
            }
        }

        return text;
    }

    // keepsOwnFiles is whether the title has Windows files of its own, which nothing in the app deletes, and
    // losesPresets whether control presets go with it.
    protected static TitleQuestion RemovalQuestion(
        string name, bool keepsOwnFiles, bool losesPresets, ICommand yes, ICommand no) =>
        new(
            TitlePageTexts.RemoveQuestion(name),
            UiLanguage.Sentences(
                keepsOwnFiles ? TitlePageTexts.RemoveExplainedWithOwnFiles : TitlePageTexts.RemoveExplained,
                losesPresets ? TitlePageTexts.OwnControlPresetsGo : string.Empty),
            TitlePageTexts.Remove,
            yes,
            CommonTexts.Cancel,
            no,
            IsDestructive: true);

    protected static ShelfMenuItem RemovalEntry(ICommand ask) =>
        new(TitlePageTexts.RemoveFromPhone, ask, IsDestructive: true);
}
