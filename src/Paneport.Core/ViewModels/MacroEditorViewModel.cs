// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.ViewModels.Shelf;

namespace Paneport.Core.ViewModels;

/// <summary>The page of the macro that the chosen control sends, and the page of the keys that fills it.</summary>
/// <remarks><see cref="ControlsEditorViewModel"/> makes it and tells it which macro shows.</remarks>
public sealed partial class MacroEditorViewModel : ObservableObject
{
    private const int AddedWait = 100;

    // The stepper of a wait counts in tens of milliseconds.
    private const int WaitUnit = 10;
    private const int ShownSteps = 6;
    private const string Change = "macro keys";

    private readonly ControlsEditorViewModel _owner;
    private readonly TimeProvider _time;
    private readonly List<RelayCommand> _commands = [];
    private readonly List<(RelayCommand Choose, RelayCommand Remove)> _rows = [];
    private readonly Dictionary<long, (BoardKey Key, MacroRecording.Press? Press)> _fingers = [];

    // The place of the macro that shows, or -1, and of its chosen step, or -1.
    private int _macro = -1;
    private int _step = -1;

    // What the page of the keys has taken so far, from the first key on.
    private Visit? _visit;
    private bool _isAdding;

    internal MacroEditorViewModel(ControlsEditorViewModel owner, TimeProvider time)
    {
        _owner = owner;
        _time = time;
        Name = new(ControlPresetTexts.MacroName, command(AskForName, () => Macro is not null));
        Play = new(
            ControlPresetTexts.MacroRuns,
            [ControlPresetTexts.Once, ControlPresetTexts.WhileHeld, ControlPresetTexts.OnAndOff],
            index => ChangeOnce("macro play", macro => macro with { Play = (MacroPlay)index }));
        Kind = new(
            ControlPresetTexts.MacroStepRow,
            [ControlPresetTexts.StepTap, ControlPresetTexts.StepHold, ControlPresetTexts.StepLetGo],
            index => ChangeStep(step => step with { Kind = (MacroStepKind)index }));
        Wait = new(
            ControlPresetTexts.MacroWait,
            1,
            500,
            number => ControlPresetTexts.Milliseconds(number * WaitUnit),
            number => ChangeStepTogether(step => step with { Milliseconds = number * WaitUnit }));
        Record = new(ControlPresetTexts.Record, command(() => OpenKeys(adding: false), () => Macro is not null));
        AddKeys = new(
            ControlPresetTexts.AddKeys,
            command(() => OpenKeys(adding: true), () => Fits(MacroStep.Tap(ControlAction.Key(4)))));
        AddWait = new(
            ControlPresetTexts.AddWait,
            command(() => Insert(MacroStep.Wait(AddedWait)), () => Fits(MacroStep.Wait(AddedWait))));
        Remove = new(
            ControlPresetTexts.DeleteMacro, command(RemoveMacro, () => Macro is not null), IsDestructive: true);

        RelayCommand command(Action execute, Func<bool> can)
        {
            var made = new RelayCommand(execute, () => _owner.IsOpen && can());
            _commands.Add(made);
            return made;
        }
    }

    /// <summary>Gets the name of the macro, and asks for another one.</summary>
    public ButtonRowViewModel Name { get; }

    /// <summary>Gets the steps of the macro, in their order.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<MacroStepRow> Steps { get; private set; } = [];

    /// <summary>Gets how often it runs, in the order of <see cref="MacroPlay"/>.</summary>
    public ChoiceRowViewModel Play { get; }

    /// <summary>Gets what says what the chosen way does.</summary>
    [ObservableProperty]
    public partial string PlayDetail { get; private set; } = string.Empty;

    /// <summary>Gets what the chosen step does with its key or button: tap it, hold it or let it go.</summary>
    public ChoiceRowViewModel Kind { get; }

    /// <summary>Gets whether <see cref="Kind"/> shows.</summary>
    [ObservableProperty]
    public partial bool HasKind { get; private set; }

    /// <summary>Gets how long the chosen wait is. Its number counts tens of milliseconds.</summary>
    public StepperRowViewModel Wait { get; }

    /// <summary>Gets whether <see cref="Wait"/> shows.</summary>
    [ObservableProperty]
    public partial bool HasWait { get; private set; }

    /// <summary>Gets the button that opens the page of the keys and records with pauses.</summary>
    public ShelfMenuItem Record { get; }

    /// <summary>Gets the button that opens the same page and adds without pauses.</summary>
    public ShelfMenuItem AddKeys { get; }

    /// <summary>Gets the button that adds a wait.</summary>
    public ShelfMenuItem AddWait { get; }

    /// <summary>Gets the button that takes the macro out of the preset.</summary>
    public ShelfMenuItem Remove { get; }

    /// <summary>Gets how many steps there are and how long they take.</summary>
    [ObservableProperty]
    public partial string Length { get; private set; } = string.Empty;

    /// <summary>Gets the sentence on the limits of a macro.</summary>
    public static string Limits => ControlPresetTexts.MacroLimits;

    /// <summary>Gets the sentence on online games.</summary>
    public static string Warning => ControlPresetTexts.MacroWarning;

    /// <summary>Gets whether the page of the keys records, with pauses.</summary>
    [ObservableProperty]
    public partial bool IsRecording { get; private set; }

    /// <summary>Gets what the page of the keys shows of the steps: the last ones up to where it writes.</summary>
    [ObservableProperty]
    public partial string Recorded { get; private set; } = string.Empty;

    private ControlMacro? Macro =>
        _macro >= 0 && _macro < _owner.Controls.Preset.Macros.Count ? _owner.Controls.Preset.Macros[_macro] : null;

    // The visit, while the macro still is as it left it; an undo ends it.
    private Visit? Current =>
        _visit is { } visit && Macro is { } macro && macro.Steps.SequenceEqual(visit.Written) ? visit : null;

    /// <summary>Takes a finger that touches a key of the page of the keys.</summary>
    /// <param name="finger">The finger, for as long as it is down.</param>
    /// <param name="key">The key.</param>
    public void Began(long finger, BoardKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!IsOnKeys || key.Usages.Count != 1 || _fingers.ContainsKey(finger))
        {
            return;
        }

        _fingers.Add(finger, (key, null));
        var press = Down(ControlAction.Key(key.Usages[0]));
        if (_fingers.ContainsKey(finger))
        {
            _fingers[finger] = (key, press);
        }
    }

    /// <summary>Takes a finger that was lifted.</summary>
    /// <param name="finger">The finger.</param>
    public void Ended(long finger)
    {
        if (_fingers.Remove(finger, out var down) && down.Press is { } press)
        {
            Up(press);
        }
    }

    /// <summary>Takes a finger that iOS took back, which counts as lifted.</summary>
    /// <param name="finger">The finger.</param>
    public void Cancelled(long finger) => Ended(finger);

    /// <summary>Tells how a key of the page of the keys is drawn.</summary>
    /// <param name="key">The key.</param>
    /// <returns>Down while a finger is on it.</returns>
    public BoardKeyState StateOf(BoardKey key) =>
        _fingers.Values.Any(down => down.Key == key) ? BoardKeyState.Down : BoardKeyState.Up;

    // A button of the lists of the page of the keys, which is a tap.
    internal void Tap(ControlAction action)
    {
        if (IsOnKeys && Down(action) is { } press)
        {
            Up(press);
        }
    }

    // The page of the keys is left: what is down gets let go. Tells whether that changed the preset.
    internal bool LeaveKeys()
    {
        var visit = Current;
        _visit = null;
        _fingers.Clear();
        if (visit is null || !visit.Recording.IsAnyDown)
        {
            return false;
        }

        var before = _owner.Controls.Preset;
        LetGo(visit, visit.Recording.Held);
        Write(visit);
        return !ReferenceEquals(before, _owner.Controls.Preset);
    }

    // Shows the macro at that place, or none.
    internal void Show(int macro, bool isOnKeys)
    {
        if (macro != _macro)
        {
            (_macro, _step, _visit) = (macro, -1, null);
        }

        var shown = Macro;
        var steps = shown?.Steps ?? [];
        if (_step >= steps.Count)
        {
            _step = -1;
        }

        Name.ButtonText = shown?.Name ?? string.Empty;
        Play.Chosen = (int)(shown?.Play ?? MacroPlay.Once);
        PlayDetail = ControlPresetTexts.PlayExplained(shown?.Play ?? MacroPlay.Once);
        var chosen = _step < 0 ? default(MacroStep?) : steps[_step];
        HasKind = chosen is { } pressed && pressed.Kind != MacroStepKind.Wait;
        HasWait = chosen is { Kind: MacroStepKind.Wait };
        if (HasKind)
        {
            Kind.Chosen = (int)chosen!.Value.Kind;
        }

        Wait.Number = HasWait ? chosen!.Value.Milliseconds / WaitUnit : AddedWait / WaitUnit;
        Wait.CanChange = _owner.IsOpen && HasWait;
        ShowRows(steps);
        Length = LengthOf(steps);
        IsRecording = isOnKeys && !_isAdding;
        ShowRecorded(isOnKeys, steps);
        foreach (var command in _commands.Concat(_rows.SelectMany(row => new[] { row.Choose, row.Remove })))
        {
            command.NotifyCanExecuteChanged();
        }
    }

    private static string LengthOf(IReadOnlyList<MacroStep> steps) => steps.Count == 0
        ? ControlPresetTexts.NoSteps
        : ControlPresetTexts.MacroLength(steps.Count, DurationOf(steps));

    // How long the steps take where nothing else holds their keys.
    private static int DurationOf(IReadOnlyList<MacroStep> steps)
    {
        var at = 0;
        Dictionary<ControlAction, int> held = [];
        foreach (var step in steps)
        {
            if (step.Kind == MacroStepKind.Down)
            {
                held.TryAdd(step.Action, at);
            }
            else if (step.Kind == MacroStepKind.Up && held.Remove(step.Action, out var since))
            {
                at = Math.Max(at, since + ControlPresetRules.ShortestPressMilliseconds);
            }
            else
            {
                at += step.Kind == MacroStepKind.Tap ? ControlPresetRules.ShortestPressMilliseconds : step.Milliseconds;
            }
        }

        return held.Values.Aggregate(
            at, (end, since) => Math.Max(end, since + ControlPresetRules.ShortestPressMilliseconds));
    }

    private bool IsOnKeys => _owner.IsOpen && _owner.Page == ControlsPage.MacroKeys && Macro is not null;

    private void OpenKeys(bool adding)
    {
        _isAdding = adding;
        _visit = null;
        _fingers.Clear();
        _owner.TurnTo(ControlsPage.MacroKeys);
    }

    private MacroRecording.Press? Down(ControlAction action)
    {
        var visit = Current;
        if (visit is null)
        {
            var steps = Macro!.Steps;
            var at = !_isAdding ? 0 : _step < 0 ? steps.Count : _step + 1;
            visit = _visit = new(
                new MacroRecording(_time, pauses: !_isAdding),
                _isAdding ? [.. steps] : [],
                at,
                _isAdding && _step >= 0,
                [.. steps]);
            if (!_isAdding)
            {
                _step = -1;
            }
        }

        if (visit.IsFull || visit.Recording.Down(action) is not { } press)
        {
            return null;
        }

        if (!FitsAll(visit))
        {
            visit.Recording.Drop(press);
            visit.IsFull = true;
            LetGo(visit, visit.Recording.Held);
            press = null;
        }

        Write(visit);
        return press;
    }

    private void Up(MacroRecording.Press press)
    {
        if (Current is not { } visit || press.Up is not null)
        {
            return;
        }

        var held = visit.Recording.Held;
        visit.Recording.Up(press);
        if (!FitsAll(visit))
        {
            visit.IsFull = true;
            LetGo(visit, held);
        }

        Write(visit);
    }

    // Lets these keys go: now, or as late as the macro has room for. Without a pause it has, because it had as the last
    // key came or went.
    private void LetGo(Visit visit, IReadOnlyList<MacroRecording.Press> held)
    {
        var recording = visit.Recording;
        foreach (var press in held.Where(press => press.Up is null))
        {
            recording.Up(press);
        }

        if (!FitsAll(visit))
        {
            var (fits, late) = (0, ControlPresetRules.MaxRunMilliseconds);
            while (late - fits > WaitUnit)
            {
                var middle = (fits + late) / 2;
                recording.Hurry(held, middle);
                (fits, late) = FitsAll(visit) ? (middle, late) : (fits, middle);
            }

            recording.Hurry(held, fits);
        }
    }

    // Whether the macro keeps the limits also once every key that is down has been let go.
    private bool FitsAll(Visit visit) => FitsSteps(visit.Compose(visit.Recording.Steps(closed: true)));

    private void Write(Visit visit)
    {
        var before = _owner.Controls.Preset;
        visit.Taken = visit.Recording.Steps(closed: false);

        // The steps whose place a recording takes stay until it has one of its own.
        if (visit.Taken.Count > 0)
        {
            var steps = visit.Compose(visit.Taken);
            visit.Written = steps;
            if (visit.MovesChoice)
            {
                _step = visit.At + visit.Taken.Count - 1;
            }

            _owner.Controls.Change(
                Change, preset => With(preset, _macro, preset.Macros[_macro] with { Steps = steps }));
        }

        // Where nothing changed, nobody else says to show it.
        if (ReferenceEquals(before, _owner.Controls.Preset))
        {
            Show(_macro, IsOnKeys);
        }
    }

    // Asks for the macro alone. What else is in the preset, such as the mouse, is made to fit as the change is taken.
    private bool FitsSteps(IReadOnlyList<MacroStep> steps) =>
        Macro is { } macro && ControlPresetRules.BrokenBy(macro with { Steps = steps }) is null;

    private bool Fits(MacroStep step) => Macro is { } macro && FitsSteps([.. macro.Steps, step]);

    private static ControlPreset With(ControlPreset preset, int at, ControlMacro macro) =>
        preset with { Macros = [.. preset.Macros.Select((one, index) => index == at ? macro : one)] };

    private void ChangeOnce(string what, Func<ControlMacro, ControlMacro> change)
    {
        _owner.Controls.EndStep();
        ChangeMacro(what, change);
        _owner.Controls.EndStep();
    }

    private void ChangeMacro(string what, Func<ControlMacro, ControlMacro> change)
    {
        if (_owner.IsOpen && Macro is not null)
        {
            var at = _macro;
            _owner.Controls.Change(what, preset => With(preset, at, change(preset.Macros[at])));
        }
    }

    private void ChangeStep(Func<MacroStep, MacroStep> change)
    {
        _owner.Controls.EndStep();
        ChangeStepTogether(change);
        _owner.Controls.EndStep();
    }

    private void ChangeStepTogether(Func<MacroStep, MacroStep> change)
    {
        var chosen = _step;
        if (chosen < 0 || !_owner.IsOpen || Macro is not { } before)
        {
            return;
        }

        ChangeMacro($"macro step {_macro} {chosen}", macro => macro with
        {
            Steps = [.. macro.Steps.Select((step, at) => at == chosen ? change(step) : step)],
        });

        // Where the macro has no time for it, the view must say so and show again what counts.
        if (ReferenceEquals(before, Macro) && change(before.Steps[chosen]) != before.Steps[chosen])
        {
            Length = ControlPresetTexts.LengthOfAFullMacro(LengthOf(before.Steps));
            OnPropertyChanged(nameof(Kind));
            OnPropertyChanged(nameof(Wait));
        }
    }

    private void Insert(MacroStep step)
    {
        if (Macro is not { } macro)
        {
            return;
        }

        var at = _step < 0 ? macro.Steps.Count : _step + 1;
        if (_step >= 0)
        {
            _step = at;
        }

        ChangeOnce("macro insert", now => now with { Steps = [.. now.Steps.Take(at), step, .. now.Steps.Skip(at)] });
    }

    private void ChooseStep(int at)
    {
        _step = _step == at ? -1 : at;
        _owner.Controls.EndStep();
        Show(_macro, IsOnKeys);
    }

    private void RemoveStep(int at)
    {
        _step = _step == at ? -1 : _step > at ? _step - 1 : _step;
        ChangeOnce("macro step", now => now with { Steps = [.. now.Steps.Where((_, index) => index != at)] });
    }

    // Every control that sends it sends nothing then, and those of the later macros keep sending theirs.
    private void RemoveMacro()
    {
        var gone = _macro;
        _owner.Controls.EndStep();
        _owner.Controls.Change("remove macro", preset => preset with
        {
            Macros = [.. preset.Macros.Where((_, at) => at != gone)],
            Controls =
            [
                .. preset.Controls.Select(control =>
                    control.Action.Kind != ControlActionKind.Macro || control.Action.Value < gone ? control
                    : control with
                    {
                        Action = control.Action.Value == gone
                            ? ControlAction.None
                            : ControlAction.Macro(control.Action.Value - 1),
                    }),
            ],
        });
        _owner.Controls.EndStep();
    }

    private void AskForName()
    {
        var asked = _macro;
        var text = Macro?.Name ?? string.Empty;
        _owner.Ask(new NameQuestion(
            ControlPresetTexts.MacroName,
            text,
            text.Length,
            FileTexts.Ok,
            new RelayCommand<string>(typed =>
            {
                _owner.Ask(null);
                if (_macro == asked
                    && ControlPresetRules.WordOf(typed ?? string.Empty, ControlPresetRules.MaxMacroNameLength) is { } name)
                {
                    ChangeOnce("macro name", macro => macro with { Name = name });
                }
            }),
            FileTexts.Cancel,
            new RelayCommand(() => _owner.Ask(null))));
    }

    private void ShowRows(IReadOnlyList<MacroStep> steps)
    {
        List<MacroStepRow> rows = [];
        for (var at = 0; at < steps.Count; at++)
        {
            if (at == _rows.Count)
            {
                var index = at;
                _rows.Add((
                    new(() => ChooseStep(index), () => _owner.IsOpen),
                    new(() => RemoveStep(index), () => _owner.IsOpen)));
            }

            var words = ControlLook.Say(steps[at], _owner.Controls.Preset);
            rows.Add(new(
                steps[at].Kind,
                string.Concat(words[..1].ToUpperInvariant(), words.AsSpan(1)),
                at == _step,
                _rows[at].Choose,
                _rows[at].Remove,
                ControlPresetTexts.DeleteStep(at + 1)));
        }

        // The same rows keep their list, so that a view builds anew only what changed.
        if (!rows.SequenceEqual(Steps))
        {
            Steps = rows;
        }
    }

    private void ShowRecorded(bool isOnKeys, IReadOnlyList<MacroStep> steps)
    {
        if (!isOnKeys)
        {
            Recorded = string.Empty;
            return;
        }

        // A recording shows nothing of the steps whose place it takes. What is added ends the line, wherever it goes.
        var end = _step < 0 ? steps.Count : _step + 1;
        List<MacroStep> shown = _isAdding ? [.. steps.Take(end)] : Current?.Taken ?? [];
        var text = string.Join(
            " → ", shown.TakeLast(ShownSteps).Select(step => ControlLook.Say(step, _owner.Controls.Preset)));
        if (shown.Count > ShownSteps)
        {
            text = $"… → {text}";
        }

        if (_isAdding && end < steps.Count)
        {
            text = $"{text} → …";
        }

        Recorded = Current is { IsFull: true } ? $"{text} {ControlPresetTexts.MacroIsFull}".TrimStart() : text;
    }

    // One visit of the page of the keys: the steps around what it takes, what it took, and what it wrote last.
    private sealed class Visit(
        MacroRecording recording, IReadOnlyList<MacroStep> around, int at, bool movesChoice,
        IReadOnlyList<MacroStep> written)
    {
        public MacroRecording Recording { get; } = recording;

        public int At { get; } = at;

        public bool MovesChoice { get; } = movesChoice;

        public IReadOnlyList<MacroStep> Written { get; set; } = written;

        public List<MacroStep> Taken { get; set; } = [];

        public bool IsFull { get; set; }

        public IReadOnlyList<MacroStep> Compose(IReadOnlyList<MacroStep> taken) =>
            [.. around.Take(At), .. taken, .. around.Skip(At)];
    }
}
