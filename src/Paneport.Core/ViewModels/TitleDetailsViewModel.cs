// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The page of one title. For a game that the user brought in it also launches it, shows why it
/// does not start, changes its main program, and removes it (docs/design/session-flow.md sections 2
/// and 3).
/// </summary>
public sealed partial class TitleDetailsViewModel : PageViewModel
{
    private readonly GameServices? _games;
    private readonly INavigator? _navigator;
    private readonly Func<PageViewModel>? _jitSetup;

    // The main program that the title's record names.
    private string? _program;

    // What the launch flow said last, as Status showed it.
    private string _launchStatus = string.Empty;

    // Readings of the entry and of the folder can overlap, as when the page is shown again. Each takes a
    // number as it begins, and an answer that comes after a later one's is dropped.
    private long _readings;
    private long _entryShown;
    private long _programsShown;

    // Whether this page started its check of an older record. It does so once, unless it was left first.
    private bool _startedFilesCheck;

    /// <summary>Creates the page.</summary>
    /// <param name="title">The title.</param>
    /// <param name="log">The log.</param>
    /// <param name="games">The services of the games, or null where there are none.</param>
    /// <param name="navigator">Opens the JIT setup page.</param>
    /// <param name="jitSetup">Makes the JIT setup page.</param>
    public TitleDetailsViewModel(
        TitleViewModel title,
        ILog log,
        GameServices? games = null,
        INavigator? navigator = null,
        Func<PageViewModel>? jitSetup = null)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(title);
        Title = title;
        _games = games;
        _navigator = navigator;
        _jitSetup = jitSetup;
    }

    /// <summary>Gets the title.</summary>
    public TitleViewModel Title { get; }

    /// <inheritdoc/>
    public override string Header => Title.Name;

    /// <summary>Gets whether this is a game that the user brought in, which the page can launch and remove.</summary>
    public bool IsLocalGame => _games is not null && Title.Title.Id.Source == TitleSource.Local;

    /// <summary>Gets why the game does not start, one reason per line, or an empty text.</summary>
    [ObservableProperty]
    public partial string Refusal { get; private set; } = string.Empty;

    /// <summary>Gets a note about the reviewed record, or an empty text.</summary>
    [ObservableProperty]
    public partial string Note { get; private set; } = string.Empty;

    /// <summary>Gets what the launch or the latest action says, or an empty text.</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = string.Empty;

    /// <summary>Gets the programs of the game's folder.</summary>
    public ObservableCollection<string> Programs { get; } = [];

    /// <summary>Gets or sets the program that the user chose, at first the main program.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ChangeProgramCommand))]
    public partial string? SelectedProgram { get; set; }

    /// <summary>Gets whether the folder holds a program besides the main one.</summary>
    [ObservableProperty]
    public partial bool OffersPrograms { get; private set; }

    /// <summary>Gets whether the game may be launched now.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaunchCommand))]
    public partial bool CanLaunch { get; private set; }

    /// <summary>Gets whether the launch waits for JIT.</summary>
    [ObservableProperty]
    public partial bool NeedsJit { get; private set; }

    /// <summary>Gets whether a launch of this title is live, which locks the removal and the program.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AskRemovalCommand))]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    [NotifyCanExecuteChangedFor(nameof(RemoveWithWindowsFilesCommand))]
    [NotifyCanExecuteChangedFor(nameof(ChangeProgramCommand))]
    public partial bool IsLaunchLive { get; private set; }

    /// <summary>
    /// Gets whether a change of the program runs. It locks the same actions, because the page still
    /// shows the old program.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AskRemovalCommand))]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    [NotifyCanExecuteChangedFor(nameof(RemoveWithWindowsFilesCommand))]
    [NotifyCanExecuteChangedFor(nameof(ChangeProgramCommand))]
    public partial bool IsChangingProgram { get; private set; }

    // Whether the title is being removed with its Windows files, which takes a while, by this page or
    // by an earlier one of the title. It locks the same actions.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AskRemovalCommand))]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    [NotifyCanExecuteChangedFor(nameof(RemoveWithWindowsFilesCommand))]
    [NotifyCanExecuteChangedFor(nameof(ChangeProgramCommand))]
    internal partial bool IsRemovingWindowsFiles { get; private set; }

    /// <summary>Gets whether the removal waits for the user to confirm it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemovalQuestion))]
    public partial bool ConfirmsRemoval { get; private set; }

    /// <summary>Gets what the removal's question says, which also tells what stays and what else goes.</summary>
    public string RemovalQuestion => UiLanguage.Sentences(
        TitleTexts.RemovalQuestion, HasOwnControlPresets ? TitlePageTexts.OwnControlPresetsGo : string.Empty);

    /// <summary>Gets whether the title was removed.</summary>
    [ObservableProperty]
    public partial bool IsRemoved { get; private set; }

    // Whether the files of a title are read once more, because an older version's record may refuse it or
    // warn of it. It is true before the page shows that record, so that no refusal shows first.
    [ObservableProperty]
    internal partial bool IsCheckingFiles { get; private set; }

    // That check, which the native page waits for before a start from the shelf; tests do too.
    internal Task FilesCheck { get; private set; } = Task.CompletedTask;

    // What the native page of the title reads besides the public properties (stage S8.5.3).
    [ObservableProperty]
    internal partial CompatTitle? Entries { get; private set; }

    internal string? ProgramInForce => _program;

    // Whether the launch flow could start something now, whatever this title's refusal says.
    [ObservableProperty]
    internal partial bool CouldStart { get; private set; }

    // Whether a launch or a game of any title is under way.
    internal bool IsLaunchBusy => _games?.Controller.IsBusy == true;

    // Whether the title has Windows files of its own on the phone, which a removal can leave or
    // delete.
    internal bool HasOwnWindowsFiles => _games?.Importer.HasOwnWindowsFiles(Title.Title.Id) == true;

    // Whether a removal deletes control presets that belong to the title alone.
    internal bool HasOwnControlPresets => _games?.Importer.HasOwnControlPresets(Title.Title.Id) == true;

    // The export, where the page offers it before a removal.
    internal SavesSection? Saves { get; init; }

    // Takes back the answer that a removal waits for a copy or an export. Any other answer stays.
    internal void ForgetFilesAreRead()
    {
        if (Status == TitleTexts.FilesAreRead)
        {
            Status = _launchStatus;
        }
    }

    /// <inheritdoc/>
    protected override async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        await RefreshAsync(cancellationToken, isLoad: true);
        if (IsCheckingFiles && FilesCheck.IsCompleted)
        {
            // Not waited for here: it waits for the importer, which the copy of another game can keep
            // busy for minutes.
            FilesCheck = CheckFilesAsync(cancellationToken);
        }

        await ListProgramsAsync(cancellationToken);
    }

    /// <inheritdoc/>
    protected override void OnShown()
    {
        if (_games is not null)
        {
            _games.Controller.PropertyChanged += OnControllerChanged;
            ShowRemoval();
            ShowLaunch();
        }
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        if (_games is not null)
        {
            _games.Controller.PropertyChanged -= OnControllerChanged;
        }
    }

    [RelayCommand(CanExecute = nameof(CanLaunch))]
    private async Task LaunchAsync(CancellationToken cancellationToken)
    {
        if (_games is null)
        {
            return;
        }

        await _games.Controller.LaunchAsync(Title.Title.Id, cancellationToken);
        ShowLaunch();
        if (!IsLaunchLive)
        {
            // The launch read the title's files again, and they may have changed since the page loaded.
            await RefreshAgainAsync(cancellationToken);
        }
    }

    [RelayCommand(CanExecute = nameof(CanChangeProgram))]
    private async Task ChangeProgramAsync(CancellationToken cancellationToken)
    {
        if (!IsLocalGame || !CanChangeProgram() || SelectedProgram is not { } program)
        {
            return;
        }

        // Play stays open: a launch waits for the change, and then checks the new program.
        IsChangingProgram = true;
        ConfirmsRemoval = false;
        Status = TitleTexts.CheckingProgram;
        try
        {
            string result;
            try
            {
                await _games!.Importer.ChangeProgramAsync(Title.Title.Id, program, cancellationToken);
                result = TitleTexts.ProgramChanged;
            }
            catch (ImportException exception)
            {
                result = exception.Message;
            }

            await RefreshAgainAsync(cancellationToken);
            await ListProgramsAsync(cancellationToken);

            // A removal that began before the change can end during any of these waits.
            if (!IsRemoved)
            {
                // Last, because the refresh shows what an earlier launch said, which was about the old program.
                Status = result;
            }
        }
        finally
        {
            IsChangingProgram = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private void AskRemoval()
    {
        if (!CanChange())
        {
            return;
        }

        // No title is removed while an export runs, so no question comes, and none for a second export.
        if (Saves?.IsBusy == true)
        {
            Status = TitleTexts.FilesAreRead;
            return;
        }

        ConfirmsRemoval = true;
    }

    [RelayCommand]
    private void KeepTitle() => ConfirmsRemoval = false;

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task RemoveAsync(CancellationToken cancellationToken) => TakeAwayAsync(withWindowsFiles: false, cancellationToken);

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task RemoveWithWindowsFilesAsync(CancellationToken cancellationToken) =>
        TakeAwayAsync(withWindowsFiles: true, cancellationToken);

    private async Task TakeAwayAsync(bool withWindowsFiles, CancellationToken cancellationToken)
    {
        if (_games is null || !ConfirmsRemoval || !CanChange())
        {
            return;
        }

        ConfirmsRemoval = false;
        var (controller, id) = (_games.Controller, Title.Title.Id);
        if (!controller.TryKeepReadersOut(out var alone))
        {
            Status = TitleTexts.FilesAreRead;
            return;
        }

        // No copy and no export reads any files until the title has gone or stays.
        using var removing = alone;

        // From here until the title has gone or stays, every page of it is busy.
        using var removal = withWindowsFiles ? controller.BeginRemovalWithFiles(id) : null;
        if (withWindowsFiles && removal is null)
        {
            return;
        }

        var filesGone = false;
        try
        {
            await (withWindowsFiles
                ? _games.Importer.RemoveWithWindowsFilesAsync(
                    id, async token => filesGone = await controller.DeleteWindowsFilesAsync(id, token), cancellationToken)
                : _games.Importer.RemoveAsync(id, cancellationToken));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ImportException)
        {
            Log.Write(LogLevel.Warning, nameof(TitleDetailsViewModel), $"Removing a title failed with {exception.GetType().Name}.");
            Status = filesGone ? TitleTexts.OnlyWindowsFilesRemoved : TitleTexts.CouldNotRemove(exception.GetType().Name);
            return;
        }

        IsRemoved = true;
        CanLaunch = false;
        OffersPrograms = false;
        Refusal = string.Empty;
        Note = string.Empty;
        Status = TitleTexts.Removed;
    }

    [RelayCommand]
    private Task OpenJitSetupAsync(CancellationToken cancellationToken) =>
        _navigator is not null && _jitSetup is not null
            ? _navigator.PushAsync(_jitSetup(), cancellationToken)
            : Task.CompletedTask;

    /// <summary>Opens the page of the game's graphics settings.</summary>
    /// <param name="cancellationToken">Cancels the page's load.</param>
    /// <returns>A task that completes when the page is shown.</returns>
    [RelayCommand]
    private Task OpenGraphicsAsync(CancellationToken cancellationToken) =>
        _navigator is not null && _games is not null
            ? _navigator.PushAsync(
                new GameGraphicsViewModel(Title.Title.Id, Title.Name, _games.Compat, _games.Controller.ScreenRefreshRate, Log),
                cancellationToken)
            : Task.CompletedTask;

    private bool CanChange() => !IsLaunchLive && !IsChangingProgram && !IsRemovingWindowsFiles;

    private bool CanChangeProgram() =>
        CanChange() && !IsRemoved && SelectedProgram is { } program && program != _program;

    // Reads the title's folder, which the page does not wait for before it shows the rest.
    private async Task ListProgramsAsync(CancellationToken cancellationToken)
    {
        if (!IsLocalGame || IsRemoved)
        {
            return;
        }

        var reading = ++_readings;
        IReadOnlyList<string> found;
        try
        {
            found = await _games!.Importer.ProgramsOfAsync(Title.Title.Id, cancellationToken);
        }
        catch (ImportException)
        {
            // The importer logged it. The page offers no other program, and a launch says what is wrong.
            found = [];
        }

        if (IsRemoved || reading < _programsShown)
        {
            return;
        }

        _programsShown = reading;
        Programs.Clear();
        foreach (var program in found)
        {
            Programs.Add(program);
        }

        SelectedProgram = found.FirstOrDefault(program => program == _program);
        OffersPrograms = found.Any(program => program != _program);
        ChangeProgramCommand.NotifyCanExecuteChanged();
    }

    // After an action, whose own answer says what went wrong. A failure to read must not leave the
    // command, because that would end the app.
    private async Task RefreshAgainAsync(CancellationToken cancellationToken)
    {
        try
        {
            await RefreshAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogLevel.Warning, nameof(TitleDetailsViewModel), $"Reading a title again failed with {exception.GetType().Name}.");
        }
    }

    // An older version stored true for what it could not rule out, which refuses or warns of a title that
    // only what was found may (C-0007 section 5). A start classifies the title anyway.
    private bool MayHoldAnOlderFinding(CompatTitle title) =>
        _program is not null
        && title.Device.Entry?.Drm is { SteamApi: true } or { SteamStub: true }
        && !IsLaunchBusy
        && Directory.Exists(_games!.Importer.InstallFolderOf(Title.Title.Id));

    // Reads the files once more. The importer works on one title's record at a time and reads it anew, so a
    // change of the program or a removal that comes first stands.
    private async Task CheckFilesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _games!.Importer.RefreshAsync(Title.Title.Id, cancellationToken);
            await RefreshAgainAsync(cancellationToken);
        }
        catch (ImportException exception)
        {
            // The page then shows what is stored.
            Log.Write(LogLevel.Warning, nameof(TitleDetailsViewModel), $"Checking a title's files failed with {exception.GetType().Name}.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The page was left, so a later load checks again.
            _startedFilesCheck = false;
        }
        finally
        {
            IsCheckingFiles = false;
            ShowLaunch();
        }
    }

    private async Task RefreshAsync(CancellationToken cancellationToken, bool isLoad = false)
    {
        if (!IsLocalGame || IsRemoved)
        {
            return;
        }

        var reading = ++_readings;
        var title = await _games!.Compat.LoadAsync(Title.Title.Id, cancellationToken);
        if (IsRemoved || reading < _entryShown)
        {
            return;
        }

        _entryShown = reading;

        // An added program always has its entry, so a page that finds none shows a removed one.
        IsRemoved |= title.Device.Status == TitleEntryStatus.Missing;
        if (IsRemoved)
        {
            return;
        }

        // The page can be older than the record: an import opens it before anything has classified the title.
        Title.Update(ImportedLibrary.TitleOf(title, Title.Name, _games.Importer));
        _program = title.Device.Entry?.Executable?.Path;
        if (isLoad && !_startedFilesCheck && MayHoldAnOlderFinding(title))
        {
            _startedFilesCheck = true;
            IsCheckingFiles = true;
        }

        var reasons = LaunchRefusal.Reasons(title);
        Refusal = string.Join(Environment.NewLine, reasons);
        Note = title.Effective.ReviewedClassification == ReviewedClassificationUse.UnreviewedBuild
            ? TitleTexts.RecordOfOtherBuild
            : string.Empty;
        ShowLaunch();
        Entries = title;
    }

    private void OnControllerChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName is nameof(GameSessionController.Phase) or nameof(GameSessionController.Message)
            or nameof(GameSessionController.CanLaunch))
        {
            ShowLaunch();
        }
        else if (change.PropertyName == nameof(GameSessionController.RemovalsWithFiles))
        {
            ShowRemoval();
        }
    }

    private void ShowRemoval()
    {
        var ended = IsRemovingWindowsFiles;
        IsRemovingWindowsFiles = _games!.Controller.IsRemovingWindowsFiles(Title.Title.Id);
        if (ended && !IsRemovingWindowsFiles && !RemoveWithWindowsFilesCommand.IsRunning)
        {
            // It was the removal of an earlier page, so this one looks whether the title has gone.
            _ = RefreshAgainAsync(CancellationToken.None);
        }
    }

    private void ShowLaunch()
    {
        if (!IsLocalGame || IsRemoved)
        {
            return;
        }

        var controller = _games!.Controller;
        var ours = controller.Title == Title.Title.Id;
        IsLaunchLive = ours && controller.Phase is GameLaunchPhase.Checking or GameLaunchPhase.Preparing
            or GameLaunchPhase.Starting or GameLaunchPhase.Launching or GameLaunchPhase.Running
            or GameLaunchPhase.Stopping;
        if (IsLaunchLive)
        {
            ConfirmsRemoval = false;
        }

        NeedsJit = ours && controller.Phase == GameLaunchPhase.NeedsJit;
        CouldStart = controller.CanLaunch;
        CanLaunch = controller.CanLaunch && Refusal.Length == 0 && !IsCheckingFiles;

        // The reasons of a refusal that the page lists already are not said twice.
        var message = ours && controller.Message != Refusal ? controller.Message : string.Empty;
        var said = controller.Unavailable ?? (!controller.SessionUsed || IsLaunchLive ? message
            : message.Length == 0 ? TitleTexts.SessionUsed
            : message + Environment.NewLine + TitleTexts.SessionUsed);

        // What the page itself said last stays until the launch flow says something.
        if (said.Length > 0 || Status == _launchStatus)
        {
            Status = said;
        }

        _launchStatus = said;
    }
}
