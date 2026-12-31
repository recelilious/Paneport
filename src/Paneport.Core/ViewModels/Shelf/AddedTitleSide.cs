// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Library;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels.Shelf;

// An added program, or the check program of the app, on its page (docs/design/native-pages.md section 11).
internal sealed class AddedTitleSide : TitleSide
{
    private readonly TitleDetailsViewModel _model;
    private readonly Dictionary<string, AsyncRelayCommand> _choices = new(StringComparer.Ordinal);
    private readonly AsyncRelayCommand _declare;
    private readonly AsyncRelayCommand _declareAndStart;
    private readonly RelayCommand _keep;

    // The declaration's question while it is asked: whether its yes also starts the program.
    private bool? _asksToStart;

    public AddedTitleSide(TitleDetailsViewModel model)
    {
        _model = model;
        _declare = new AsyncRelayCommand(() => DeclareAndAsync(start: false));
        _declareAndStart = new AsyncRelayCommand(() => DeclareAndAsync(start: true));
        _keep = new RelayCommand(() =>
        {
            _asksToStart = null;
            RaiseChanged(redrawSwitch: true);
        });
    }

    public override PageViewModel Model => _model;

    private bool CanChange => !_model.IsLaunchLive && !_model.IsChangingProgram && !_model.IsRemovingWindowsFiles;

    private bool IsInstalled => _model.Title.Title.InstallState.Status != InstallStatus.NotInstalled;

    // A record of another build says so in the place of its notes.
    private string Notes => _model.Note.Length > 0 ? _model.Note : _model.Entries?.Effective.LatestNotes ?? string.Empty;

    // Nothing but the declaration stands between the player and the start.
    private bool OnlyDeclarationMissing => _model is { CanDeclare: true, CouldStart: true };

    public override TitleState Read() => _model.Title.Title.IsBuiltIn ? OfTheApp(ReadAdded()) : ReadAdded();

    // Nothing of the check program can be changed but its settings, and nobody rates it. What the app says of a start
    // goes before the words on what the program is for. A program that is not the reviewed one cannot be declared free
    // of CEG here, so it does not start.
    private TitleState OfTheApp(TitleState state) => state with
    {
        SourceLine = GameCheckTexts.ComesWithPaneport,
        CanAct = state.CanAct && _model.CanLaunch,
        Line = state.Line.Length > 0 ? state.Line
            : _model.Refusal.Length > 0 ? _model.Refusal
            : GameCheckTexts.Explained,
        Rating = null,
        Menu = [],
        Question = null,
        OffersPrograms = false,
        Program = string.Empty,
        ProgramMenu = [],
        OffersSwitch = false,
    };

    private TitleState ReadAdded()
    {
        var removable = _model.IsLocalGame && !_model.IsRemoved && _model.AskRemovalCommand.CanExecute(null);
        return Button() with
        {
            SourceLine = TitlePageTexts.FromFile,
            Rating = TitleRating.Of(_model.Entries),
            HasSettings = _model.IsLocalGame && !_model.IsRemoved && IsInstalled,
            Menu = removable ? [[RemovalEntry(_model.AskRemovalCommand)]] : [],
            Question = Question(),
            OffersPrograms = _model.OffersPrograms,
            Program = _model.ProgramInForce is { } program ? FileOf(program) : string.Empty,
            ProgramMenu = _model.Programs.Count > 0 ? [[.. _model.Programs.Select(Choice)]] : [],
            SectionHeader = TitlePageTexts.Program,
            OffersSwitch = _model.CanDeclare || _model.IsDeclared,
            IsSwitchOn = _model.IsDeclared,
            SwitchText = TitleTexts.NoCopyProtection,
            SwitchNote = TitlePageTexts.DeclarationExplained,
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

    public override Task ActAsync(CancellationToken cancellationToken)
    {
        if (!_model.CanLaunch && OnlyDeclarationMissing)
        {
            _asksToStart = true;
            RaiseChanged(redrawSwitch: false);
            return Task.CompletedTask;
        }

        return _model.LaunchCommand.ExecuteAsync(null);
    }

    // The switch declares that the program has no copy protection, which is asked first.
    public override async Task SwitchAsync(bool on)
    {
        if (on && !_model.IsDeclared)
        {
            _asksToStart = false;
            RaiseChanged(redrawSwitch: false);
            return;
        }

        if (!on)
        {
            await _model.RevokeCommand.ExecuteAsync(null);
        }

        RaiseChanged(redrawSwitch: true);
    }

    private async Task DeclareAndAsync(bool start)
    {
        _asksToStart = null;
        RaiseChanged(redrawSwitch: false);
        await _model.DeclareCommand.ExecuteAsync(null);
        RaiseChanged(redrawSwitch: true);
        if (start && _model.CanLaunch)
        {
            await _model.LaunchCommand.ExecuteAsync(null);
        }
    }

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

        // Nothing is said, and nothing starts, before the title's entries are read.
        if (_model.Entries is null)
        {
            return Start(canAct: false, string.Empty);
        }

        if (_model.CanLaunch)
        {
            return Start(canAct: true, _model.Status);
        }

        if (OnlyDeclarationMissing)
        {
            return Start(canAct: true, _model.Status);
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
            return _model.OffersPrograms ? TitlePageTexts.ChooseProgramBelow : LaunchTexts.NoProgram;
        }

        var reasons = _model.Refusal.Split(Environment.NewLine);
        string[] markers = [LaunchTexts.SteamApiTrue, LaunchTexts.SteamStubTrue, LaunchTexts.CegYes, LaunchTexts.CegUnknown];
        if (reasons.Intersect(markers).Any())
        {
            return TitlePageTexts.NeedsSteam;
        }

        return reasons.Contains(LaunchTexts.NotClassifiedFiles) ? LaunchTexts.NotClassifiedFiles : _model.Refusal;
    }

    private TitleQuestion? Question()
    {
        if (_model.ConfirmsRemoval)
        {
            return RemovalQuestion(
                _model.Header,
                _model.HasOwnWindowsFiles,
                _model.HasOwnControlPresets,
                _model.RemoveCommand,
                _model.RemoveWithWindowsFilesCommand,
                _model.KeepTitleCommand);
        }

        if (_asksToStart is not { } start || !_model.CanDeclare || !CanChange)
        {
            return null;
        }

        return new(
            TitlePageTexts.DeclarationQuestion,
            TitleTexts.Declaration,
            start ? TitlePageTexts.HasNoneStart : TitlePageTexts.HasNone,
            start ? _declareAndStart : _declare,
            CommonTexts.Cancel,
            _keep,
            IsDestructive: false);
    }

    private static string FileOf(string program) => program[(program.LastIndexOf('/') + 1)..];

    // The command of a program stays the same object, so that an unchanged menu compares as unchanged.
    private ShelfMenuItem Choice(string program)
    {
        if (!_choices.TryGetValue(program, out var choose))
        {
            _choices[program] = choose = new AsyncRelayCommand(() =>
            {
                _model.SelectedProgram = program;
                return _model.ChangeProgramCommand.ExecuteAsync(null);
            });
        }

        var folder = program.LastIndexOf('/');
        return new(FileOf(program), choose, program == _model.ProgramInForce, folder < 0 ? string.Empty : program[..folder]);
    }
}
