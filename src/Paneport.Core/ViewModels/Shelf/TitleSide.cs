// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using Paneport.Core.Covers;
using Paneport.Core.Library;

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

    // The section under the settings holds the program of the title, where the player may choose
    // it, and for a Steam game that may be started without Steam the switch for that.
    public bool OffersSwitch { get; init; }

    public bool IsSwitchOn { get; init; }

    public string SwitchText { get; init; } = string.Empty;

    // The note under the section, or an empty text.
    public string SwitchNote { get; init; } = string.Empty;

    // Whether the program and the switch can be changed now.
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

    // What is read of the title again when the page is back on the screen.
    public abstract Task ReadAgainAsync();

    // The player moved the switch.
    public virtual Task SwitchAsync(bool on) => Task.CompletedTask;

    // The page left the screen, and with it what it was asking for itself.
    public virtual void Leave()
    {
    }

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

    // A title with Windows files of its own has two ways to be removed, as iOS has them for an app:
    // the one that keeps them stands first, and the yes, which is red, deletes them too. losesPresets is
    // whether control presets go with the title, whichever of the two it is.
    protected static TitleQuestion RemovalQuestion(
        string name, bool hasOwnFiles, bool losesPresets, ICommand remove, ICommand removeWithFiles, ICommand no)
    {
        var presets = losesPresets ? TitlePageTexts.OwnControlPresetsGo : string.Empty;
        var question = new TitleQuestion(
            TitlePageTexts.RemoveQuestion(name),
            UiLanguage.Sentences(TitlePageTexts.RemoveExplained, presets),
            TitlePageTexts.Remove,
            remove,
            CommonTexts.Cancel,
            no,
            IsDestructive: true);
        return hasOwnFiles
            ? question with
            {
                Text = UiLanguage.Sentences(
                    TitlePageTexts.RemoveExplainedWithOwnFiles, presets, TitlePageTexts.NothingComesBack),
                OtherText = TitlePageTexts.RemoveOnlyGame,
                Other = remove,
                YesText = TitlePageTexts.RemoveWindowsFilesToo,
                Yes = removeWithFiles,
            }
            : question;
    }

    protected static ShelfMenuItem RemovalEntry(ICommand ask) =>
        new(TitlePageTexts.RemoveFromPhone, ask, IsDestructive: true);

    // Nothing can start before the player has said which program it is, so the button itself asks for
    // it: the row of the program stands at the end of a long page.
    protected static TitleState ChooseProgram(string line) =>
        new(TitleAction.ChooseProgram, TitlePageTexts.ChooseProgram, CanAct: true) { Line = line };

    protected static string FileNameOf(string program) => program[(program.LastIndexOf('/') + 1)..];

    // The menu of the programs, each with its folder under it. While none is in force, the one that
    // most likely starts the title says so, as in the sheet that adds a program.
    protected static IReadOnlyList<IReadOnlyList<ShelfMenuItem>> ProgramMenu(
        IReadOnlyList<string> programs, string? inForce, string title, Func<string, ICommand> choose)
    {
        var likely = inForce is null && programs.Count > 1 ? LikelyProgram.Of(programs, title) : null;
        ShelfMenuItem entry(string program)
        {
            var file = FileNameOf(program);
            List<string> below = program.Length > file.Length ? [program[..^(file.Length + 1)]] : [];
            if (program == likely)
            {
                below.Add(TitlePageTexts.ProbablyThisOne);
            }

            return new(file, choose(program), program == inForce, string.Join(" · ", below));
        }

        return programs.Count > 0 ? [[.. programs.Select(entry)]] : [];
    }
}
