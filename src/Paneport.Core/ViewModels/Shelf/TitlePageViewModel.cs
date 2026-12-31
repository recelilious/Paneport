// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Covers;
using Paneport.Core.Library;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The native page of one title, a Steam game or an added program
/// (<c>docs/design/native-pages.md</c> section 11). One of the two page models keeps the rules; this page
/// says what to show of it.
/// </summary>
public sealed partial class TitlePageViewModel : PageViewModel, IQuestionSource
{
    private readonly TitleSide _side;
    private readonly INavigator _navigator;
    private readonly DeveloperMode _developer;
    private readonly Func<bool>? _mayStart;

    // While the start that the shelf asked for waits: completes when the title is not busy any more, or when the
    // player has given it up.
    private TaskCompletionSource? _waits;
    private bool _shownBefore;
    private bool _checked;
    private bool _left;
    private bool _shown;

    internal TitlePageViewModel(
        TitleId id,
        string name,
        TitleSide side,
        TitleSettingsViewModel? settings,
        DeveloperMode developer,
        INavigator navigator,
        ILog log,
        Func<bool>? mayStart = null)
        : base(log)
    {
        _mayStart = mayStart;
        _side = side;
        _navigator = navigator;
        _developer = developer;
        Id = id;
        Header = name;
        CoverInitial = CoverColors.InitialOf(name);
        Colors = CoverColors.For(id);
        Settings = settings;
        side.Changed += OnSideChanged;
        Update();
    }

    /// <summary>Gets the title's identity.</summary>
    public TitleId Id { get; }

    /// <inheritdoc/>
    public override string Header { get; }

    /// <summary>Gets the character of the cover.</summary>
    public string CoverInitial { get; }

    /// <summary>Gets the colours of the cover.</summary>
    public CoverColors Colors { get; }

    /// <summary>Gets the title's own cover, or null where only the plain one can show.</summary>
    [ObservableProperty]
    public partial TitleCover? Cover { get; private set; }

    /// <summary>Gets the grey line under the name.</summary>
    [ObservableProperty]
    public partial string SourceLine { get; private set; } = string.Empty;

    /// <summary>Gets the rating; null shows nothing.</summary>
    [ObservableProperty]
    public partial TitleRating? Rating { get; private set; }

    /// <summary>Gets what the main button does; <see cref="TitleAction.None"/> for no button.</summary>
    [ObservableProperty]
    public partial TitleAction Action { get; private set; }

    /// <summary>Gets what the button says.</summary>
    [ObservableProperty]
    public partial string ActionText { get; private set; } = string.Empty;

    /// <summary>Gets what a screen reader says for the button.</summary>
    [ObservableProperty]
    public partial string ActionLabel { get; private set; } = string.Empty;

    /// <summary>Gets whether the button can be tapped; false shows it grey.</summary>
    [ObservableProperty]
    public partial bool CanAct { get; private set; }

    /// <summary>
    /// Gets the sections of the menu that a tap on the button opens, which are those of <see cref="Program"/>
    /// for <see cref="TitleAction.ChooseProgram"/>. Without one, a tap runs the command.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<IReadOnlyList<ShelfMenuItem>> ActionMenu { get; private set; } = [];

    /// <summary>Gets whether the button shows iOS's waiting sign.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    /// <summary>Gets the part of the bar under the button, from 0 to 1, or null for no bar.</summary>
    [ObservableProperty]
    public partial double? Progress { get; private set; }

    /// <summary>Gets the line under the button, which may hold several lines, or an empty text.</summary>
    [ObservableProperty]
    public partial string Line { get; private set; } = string.Empty;

    /// <summary>Gets what a screen reader says for the menu's button.</summary>
    public string MenuLabel { get; } = TitlePageTexts.More;

    /// <summary>Gets the sections of the menu; without one there is no button.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<IReadOnlyList<ShelfMenuItem>> Menu { get; private set; } = [];

    /// <inheritdoc/>
    [ObservableProperty]
    public partial TitleQuestion? Question { get; private set; }

    /// <summary>Gets whether the settings show.</summary>
    [ObservableProperty]
    public partial bool HasSettings { get; private set; }

    /// <summary>Gets the rows of the settings, or null where the app has no compatibility database.</summary>
    public TitleSettingsViewModel? Settings { get; }

    /// <summary>
    /// Gets whether the section under the settings shows: an added program's, or that of a Steam
    /// game whose program the player may choose or which may be started without Steam.
    /// </summary>
    [ObservableProperty]
    public partial bool HasSection { get; private set; }

    /// <summary>Gets the heading of that section.</summary>
    public string SectionHeader { get; } = TitlePageTexts.HowItStarts;

    /// <summary>Gets whether the row of the program that starts shows.</summary>
    [ObservableProperty]
    public partial bool OffersPrograms { get; private set; }

    /// <summary>Gets the row of the program that starts.</summary>
    public SettingRowViewModel Program { get; } = new(TitlePageTexts.WhichStarts);

    /// <summary>Gets whether the section has its switch.</summary>
    [ObservableProperty]
    public partial bool OffersSwitch { get; private set; }

    /// <summary>Gets what the switch says, which a screen reader says for it too.</summary>
    [ObservableProperty]
    public partial string SwitchText { get; private set; } = string.Empty;

    /// <summary>Gets the note under the section, or an empty text.</summary>
    [ObservableProperty]
    public partial string SwitchNote { get; private set; } = string.Empty;

    /// <summary>Gets whether the switch is on.</summary>
    [ObservableProperty]
    public partial bool IsSwitchOn { get; private set; }

    /// <summary>Gets whether the switch can be touched.</summary>
    [ObservableProperty]
    public partial bool CanSwitch { get; private set; }

    /// <summary>Gets the heading of what the developer mode adds.</summary>
    public string FactsHeader { get; } = DeveloperTexts.OnATitle;

    /// <summary>Gets what the developer mode adds: how the title starts, and why. It is empty while the mode is off.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PlainRowViewModel> Facts { get; private set; } = [];

    // The check that the first load started, which nothing else awaits; tests do.
    internal Task OpenCheck { get; private set; } = Task.CompletedTask;

    // The start that a tap on the shelf asked for, which nothing else awaits; tests do.
    internal Task StartFromTheShelf { get; private set; } = Task.CompletedTask;

    // The reading that the latest return to the page started, which nothing else awaits; tests do.
    internal Task Reload { get; private set; } = Task.CompletedTask;

    /// <inheritdoc/>
    protected override async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        await Task.WhenAll(
            _side.Model.LoadAsync(cancellationToken),
            _developer.LoadAsync(cancellationToken),
            Settings?.LoadAsync(cancellationToken) ?? Task.CompletedTask);
        if (_side.Model.LoadError is not null)
        {
            // The model logged what failed; this page says the same as it would.
            throw new InvalidOperationException();
        }

        cancellationToken.ThrowIfCancellationRequested();
        Update();
        if (!_checked)
        {
            _checked = true;
            OpenCheck = _side.CheckOnOpenAsync();
            if (_mayStart is not null && _shown)
            {
                StartFromTheShelf = StartAfterAsync(OpenCheck, _mayStart);
            }
        }
    }

    // The player tapped Start on the shelf. The files of a Steam game may have to be checked first. The start is given
    // up when the player leaves the page meanwhile, or does or is asked something else.
    private async Task StartAfterAsync(Task check, Func<bool> mayStart)
    {
        var waits = _waits = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            await check;

            // Another check of these files may have run already.
            if (IsBusy)
            {
                await waits.Task;
            }

            if (_waits == waits && Question is null && Action == TitleAction.Start && mayStart())
            {
                _waits = null;
                await ActAsync(CancellationToken.None);
            }
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(TitlePageViewModel), $"Starting from the shelf failed with {exception.GetType().Name}.");
        }
        finally
        {
            if (_waits == waits)
            {
                _waits = null;
            }
        }
    }

    /// <inheritdoc/>
    protected override void OnShown()
    {
        _shown = true;
        _side.Model.NotifyShown();
        _side.Model.PropertyChanged += OnModelChanged;
        Update();

        // The app's own settings, or an added program, may have changed on another tab.
        if (_shownBefore)
        {
            Reload = ReloadAsync();
        }

        _shownBefore = true;
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        _shown = false;
        GiveUpTheStart();
        _side.Model.PropertyChanged -= OnModelChanged;
        _side.Leave();
        _side.Model.NotifyHidden();
    }

    private static bool SameEntries(
        IReadOnlyList<IReadOnlyList<ShelfMenuItem>> left, IReadOnlyList<IReadOnlyList<ShelfMenuItem>> right) =>
        left.Count == right.Count && left.Zip(right).All(pair => pair.First.SequenceEqual(pair.Second));

    private async Task ReloadAsync()
    {
        try
        {
            // The page of a Steam game follows its sources by itself.
            await Task.WhenAll(
                Settings?.LoadAsync(CancellationToken.None) ?? Task.CompletedTask,
                Id.Source == TitleSource.Local ? _side.Model.LoadAsync(CancellationToken.None) : Task.CompletedTask);
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(TitlePageViewModel), $"Reading the settings failed with {exception.GetType().Name}.");
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs change) => Update();

    private void OnSideChanged(bool redrawSwitch)
    {
        Update();
        if (redrawSwitch)
        {
            OnPropertyChanged(nameof(IsSwitchOn));
        }
    }

    // Takes the whole state again; a property raises its event only when its value changed.
    private void Update()
    {
        var state = _side.Read();
        SourceLine = state.SourceLine;
        Cover = state.Cover;
        Rating = state.Rating;
        Action = state.Action;
        ActionText = state.ActionText;
        ActionLabel = state.ActionLabel;
        CanAct = state.CanAct;
        IsBusy = state.IsBusy;
        Progress = state.Progress;
        Line = state.Line;
        if (!SameEntries(Menu, state.Menu))
        {
            Menu = state.Menu;
        }

        // An alert on the screen cannot change, so the same thing keeps the question that was made first.
        if (state.Question is null || Question is null || state.Question.Title != Question.Title
            || state.Question.YesText != Question.YesText)
        {
            Question = state.Question;
        }

        HasSettings = state.HasSettings && Settings is not null;
        OffersPrograms = state.OffersPrograms;
        SwitchText = state.SwitchText;
        SwitchNote = state.SwitchNote;
        OffersSwitch = state.OffersSwitch;
        HasSection = OffersPrograms || OffersSwitch;
        IsSwitchOn = state.IsSwitchOn;
        CanSwitch = state.CanChange;
        Program.Value = state.Program;
        Program.CanChange = state.CanChange;
        if (!SameEntries(Program.Menu, state.ProgramMenu))
        {
            Program.Menu = state.ProgramMenu;
        }

        ActionMenu = Action == TitleAction.ChooseProgram ? Program.Menu : [];

        ShowFacts(state.Facts);

        // The page of a removed program closes by itself. A hidden page does so when it is shown again.
        if (state.IsRemoved && _shown && !_left)
        {
            _left = true;
            _navigator.GoBackFrom(this);
        }
    }

    // A row stays the same object for as long as its fact is known.
    private void ShowFacts(IReadOnlyList<TitleFact> facts)
    {
        List<PlainRowViewModel> rows = [];
        if (_developer.IsOn)
        {
            foreach (var fact in facts.Where(fact => fact.Text.Length > 0))
            {
                var row = Facts.FirstOrDefault(row => row.Name == fact.Name) ?? new(fact.Name, RowKind.Fact);
                row.Value = fact.IsSentence ? string.Empty : fact.Text;
                row.Detail = fact.IsSentence ? fact.Text : string.Empty;
                rows.Add(row);
            }
        }

        if (!rows.SequenceEqual(Facts))
        {
            Facts = rows;
        }
    }

    partial void OnIsBusyChanged(bool value)
    {
        if (!value)
        {
            _waits?.TrySetResult();
        }
    }

    // Whatever the player answers, they have turned to something else than the start that waits.
    partial void OnQuestionChanged(TitleQuestion? value)
    {
        if (value is not null)
        {
            GiveUpTheStart();
        }
    }

    private void GiveUpTheStart()
    {
        _waits?.TrySetResult();
        _waits = null;
    }

    [RelayCommand]
    private Task ActAsync(CancellationToken cancellationToken)
    {
        GiveUpTheStart();
        return CanAct && ActionMenu.Count == 0 ? _side.ActAsync(cancellationToken) : Task.CompletedTask;
    }

    [RelayCommand]
    private Task SwitchAsync(bool on) => CanSwitch ? _side.SwitchAsync(on) : Task.CompletedTask;
}
