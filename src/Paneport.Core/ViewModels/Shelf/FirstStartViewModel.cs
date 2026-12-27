// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Hosting;
using Paneport.Core.Steam;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The first start: a page over the whole frame with three steps, for a phone on which nothing was set up
/// yet (<c>docs/design/native-pages.md</c>).
/// </summary>
public sealed partial class FirstStartViewModel : PageViewModel
{
    private readonly ShelfCatalog _catalog;
    private readonly AppServices _services;
    private readonly IUiDispatcher _dispatcher;
    private readonly INavigator _navigator;
    private readonly ICommand _addFromFile;
    private readonly Action _end;
    private readonly Action<bool> _listener;
    private bool _helpersReady;

    internal FirstStartViewModel(
        ShelfCatalog catalog,
        AppServices services,
        IUiDispatcher dispatcher,
        INavigator navigator,
        ICommand addFromFile,
        Action end)
        : base(services.Log)
    {
        _catalog = catalog;
        _services = services;
        _dispatcher = dispatcher;
        _navigator = navigator;
        _addFromFile = addFromFile;
        _end = end;
        _listener = _ => Update();
        Later = new(FirstStartTexts.Later, new RelayCommand(end));
        Update();
    }

    /// <inheritdoc/>
    public override string Header => FirstStartTexts.Header;

    /// <summary>Gets the sentences under the heading.</summary>
    public string Introduction { get; } = FirstStartTexts.Introduction;

    /// <summary>Gets the three steps in order. The list is replaced when a state changes.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<FirstStartStep> Steps { get; private set; } = [];

    /// <summary>Gets the main button of the current step.</summary>
    [ObservableProperty]
    public partial ShelfMenuItem MainButton { get; private set; } = null!;

    /// <summary>Gets the other button of the current step, or null.</summary>
    [ObservableProperty]
    public partial ShelfMenuItem? SecondButton { get; private set; }

    /// <summary>Gets the button that ends the first start at any step.</summary>
    public ShelfMenuItem Later { get; }

    // The catalog follows the library and the session, and posts what they raise to the UI thread.
    /// <inheritdoc/>
    protected override void OnShown()
    {
        _catalog.Attach(_listener);
        Update();
    }

    /// <inheritdoc/>
    protected override void OnHidden() => _catalog.Detach(_listener);

    private void Update()
    {
        // A kept sign-in counts while the session is not up: a player leaves the app at step 2, and the
        // connection is lost meanwhile.
        var games = _services.Steam.SignInState == SteamSignInState.SignedIn || _catalog.HasTitles
            || _services.Steam.Status is { SignInSaved: true, State: not SteamSessionState.SigningOut };
        var current = !games ? 1 : !_helpersReady ? 2 : 3;

        FirstStartStep step(int number, string name, string detail, bool done) => new(
            number,
            name,
            detail,
            number == current ? FirstStartStepState.Current : done ? FirstStartStepState.Done : FirstStartStepState.Open);
        FirstStartStep[] steps =
        [
            step(1, FirstStartTexts.GamesName, FirstStartTexts.GamesDetail, games),
            step(2, FirstStartTexts.HelpersName, FirstStartTexts.HelpersDetail, _helpersReady),
            step(3, FirstStartTexts.GameName, FirstStartTexts.GameDetail, done: false),
        ];
        if (!steps.SequenceEqual(Steps))
        {
            Steps = steps;
        }

        // The buttons are records, so one that says and does the same raises no change.
        switch (current)
        {
            case 1:
                ShelfMenuItem? add = _services.Games is null ? null : new(ShelfTexts.AddFromFile, _addFromFile);
                if (_services.SteamLibrary is not null)
                {
                    MainButton = new(LibraryTexts.SignInToSteam, SignInCommand);
                    SecondButton = add;
                }
                else
                {
                    // A phone with neither way gets no first start.
                    MainButton = add!;
                    SecondButton = null;
                }

                break;
            case 2:
                MainButton = new(FirstStartTexts.HelpersReady, ConfirmHelpersCommand);
                SecondButton = new(FirstStartTexts.WhyHelpers, ShowHelpCommand);
                break;
            default:
                MainButton = new(FirstStartTexts.ToShelf, FinishCommand);
                SecondButton = null;
                break;
        }
    }

    [RelayCommand]
    private Task SignInAsync(CancellationToken cancellationToken) =>
        _navigator.PushAsync(new SignInViewModel(_services.Steam, _dispatcher, _navigator, Log), cancellationToken);

    [RelayCommand]
    private void ConfirmHelpers()
    {
        _helpersReady = true;
        Update();
    }

    [RelayCommand]
    private Task ShowHelpAsync(CancellationToken cancellationToken) =>
        _navigator.PushAsync(new HelpPageViewModel(Log), cancellationToken);

    [RelayCommand]
    private void Finish() => _end();
}
