// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Library;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels.Shelf;

// An added program, or the check program of the app, on its page (docs/design/native-pages.md section 11).
internal sealed class AddedTitleSide : TitleSide
{
    private readonly TitleDetailsViewModel _model;
    private readonly Dictionary<string, AsyncRelayCommand> _choices = new(StringComparer.Ordinal);

    public AddedTitleSide(TitleDetailsViewModel model)
        : base(model.Title.Title.Id, model.Saves) => _model = model;

    public override PageViewModel Model => _model;

    protected override (ICommand Keep, ICommand Ask) Removal => (_model.KeepTitleCommand, _model.AskRemovalCommand);

    protected override void ForgetFilesAreRead() => _model.ForgetFilesAreRead();

    private bool CanChange => !_model.IsLaunchLive && !_model.IsChangingProgram && !_model.IsRemovingWindowsFiles;

    private bool IsInstalled => _model.Title.Title.InstallState.Status != InstallStatus.NotInstalled;

    // Whether the player is told before the start that the program will most likely not open. A
    // wrapper does not keep the start back.
    public bool Warns =>
        _model.CanLaunch && _model.Entries?.Effective.Drm?.SteamStub == true && !_model.Title.Title.IsBuiltIn;

    // A record of another build says so in the place of its notes.
    private string Notes => _model.Note.Length > 0 ? _model.Note : _model.Entries?.Effective.LatestNotes ?? string.Empty;

    public override TitleState Read() => _model.Title.Title.IsBuiltIn
        ? OfTheApp(ReadAdded())
        : WithExport(ReadAdded(), IsInstalled && !_model.IsRemoved);

    // Nothing of the check program can be changed but its settings, and nobody rates it. What the app says of a start
    // goes before the words on what the program is for.
    private TitleState OfTheApp(TitleState state) => state with
    {
        SourceLine = GameCheckTexts.ComesWithPaneport,
        Line = state.Line.Length > 0 ? state.Line
            : _model.Refusal.Length > 0 ? _model.Refusal
            : GameCheckTexts.Explained,
        Rating = null,
        Menu = [],
        Question = null,
        OffersPrograms = false,
        Program = string.Empty,
        ProgramMenu = [],
    };

    private TitleState ReadAdded()
    {
        var removable = _model.IsLocalGame && !_model.IsRemoved && _model.AskRemovalCommand.CanExecute(null);
        var button = Button();

        // A removal that has to wait says so also where the button's line says something else.
        if (_model.Status == TitleTexts.FilesAreRead && !button.Line.Contains(_model.Status, StringComparison.Ordinal))
        {
            button = button with { Line = Lines(_model.Status, button.Line) };
        }

        return button with
        {
            SourceLine = TitlePageTexts.FromFile,
            Rating = TitleRating.Of(_model.Entries),
            HasSettings = _model.IsLocalGame && !_model.IsRemoved && IsInstalled,
            Menu = removable ? [[RemovalEntry(_model.AskRemovalCommand)]] : [],
            Question = Question(),
            OffersPrograms = _model.OffersPrograms,
            Program = _model.ProgramInForce is { } program ? FileNameOf(program)
                : _model.OffersPrograms ? TitlePageTexts.NotChosenYet
                : string.Empty,
            ProgramMenu = ProgramMenu(_model.Programs, _model.ProgramInForce, _model.Header, CommandOf),
            CanChange = CanChange,
            IsRemoved = _model.IsRemoved,
            Facts =
            [
                // A file's name is a value, which the row cuts at any letter.
                new(DeveloperTexts.Program, _model.ProgramInForce ?? string.Empty),
                new(TitleTexts.LaunchPath, _model.Title.LaunchPathText),
                new(DeveloperTexts.Reasons, _model.Refusal, IsSentence: true),
                new(DeveloperTexts.ReportNotes, Notes, IsSentence: true),
            ],
        };
    }

    // What an older version's record says is checked first, which the start from the shelf waits for.
    public override Task CheckOnOpenAsync() => _model.FilesCheck;

    public override Task ReadAgainAsync() => _model.LoadAsync(CancellationToken.None);

    public override Task ActAsync(CancellationToken cancellationToken) => _model.LaunchCommand.ExecuteAsync(null);

    // An added program has no switch.
    public override Task SwitchAsync(bool on) => Task.CompletedTask;

    // The first row that fits counts.
    private TitleState Button()
    {
        if (_model.IsRemovingWindowsFiles)
        {
            return Start(canAct: false, TitleTexts.Removing) with { IsBusy = true };
        }

        if (!_model.IsLocalGame)
        {
            return Start(canAct: false, TitleTexts.StartsNoGames);
        }

        if (!IsInstalled)
        {
            return Start(canAct: false, LaunchTexts.FolderMissing);
        }

        if (_model.IsLaunchLive)
        {
            return Start(canAct: false, _model.Status) with { IsBusy = true };
        }

        if (_model.IsChangingProgram)
        {
            return Start(canAct: false, TitleTexts.CheckingProgram) with { IsBusy = true };
        }

        if (_model.IsCheckingFiles)
        {
            return Start(canAct: false, TitleTexts.Checking) with { IsBusy = true };
        }

        // Nothing is said, and nothing starts, before the title's entries are read.
        if (_model.Entries is null)
        {
            return Start(canAct: false, string.Empty);
        }

        // The menu of the row can be opened whatever the launch flow does, and so can the button's.
        if (_model.Entries.Effective.Executable is null && _model.OffersPrograms)
        {
            return ChooseProgram(Lines(_model.Status, TitlePageTexts.ProgramNotKnown));
        }

        if (_model.CanLaunch)
        {
            return Start(canAct: true, Lines(_model.Status, Warns ? TitlePageTexts.ProtectedCanBeTried : string.Empty));
        }

        if (!_model.CouldStart)
        {
            // This title's own launch was answered above, so a busy launch flow is at another's.
            var waits = _model.Status.Length == 0 && _model.IsLaunchBusy;
            return Start(canAct: false, waits ? TitlePageTexts.AnotherIsStarting : _model.Status);
        }

        var why = WhyRefused();
        return Start(canAct: false, Lines(_model.Status == why ? string.Empty : _model.Status, why));
    }

    private TitleState Start(bool canAct, string line) => new(TitleAction.Start, ShelfTexts.Start, canAct)
    {
        ActionLabel = ShelfTexts.StartOf(_model.Header),
        Line = line,
    };

    // The reasons of the refusal in plain words; the technical ones are for the developer mode.
    private string WhyRefused()
    {
        if (_model.Refusal.Length == 0)
        {
            return string.Empty;
        }

        if (_model.Entries?.Effective.Executable is null)
        {
            return LaunchTexts.NoProgram;
        }

        var reasons = _model.Refusal.Split(Environment.NewLine);
        if (reasons.Contains(LaunchTexts.SteamApiTrue))
        {
            return TitlePageTexts.NeedsSteam;
        }

        return reasons.Contains(LaunchTexts.NotClassifiedFiles) ? LaunchTexts.NotClassifiedFiles : _model.Refusal;
    }

    private TitleQuestion? Question() => _model.ConfirmsRemoval
        ? RemovalQuestion(
            _model.Header,
            _model.HasOwnWindowsFiles,
            _model.HasOwnControlPresets,
            _model.RemoveCommand,
            _model.RemoveWithWindowsFilesCommand,
            _model.KeepTitleCommand,
            ExportFirst)
        : null;

    // The command of a program stays the same object, so that an unchanged menu compares as unchanged.
    private AsyncRelayCommand CommandOf(string program)
    {
        if (!_choices.TryGetValue(program, out var choose))
        {
            _choices[program] = choose = new AsyncRelayCommand(() =>
            {
                _model.SelectedProgram = program;
                return _model.ChangeProgramCommand.ExecuteAsync(null);
            });
        }

        return choose;
    }
}
