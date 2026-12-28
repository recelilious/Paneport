// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The first page of the sheet that comes when a launch needs the preparation (JIT). It follows the
/// preparation and starts the game once it is done.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "The source has no timer or wait handle to free.")]
public sealed partial class PreparationViewModel : PageViewModel
{
    // How long the app is in front without an attach before the sheet says so.
    private static readonly TimeSpan s_connectBound = TimeSpan.FromSeconds(10);

    private readonly AppServices _services;
    private readonly GameServices _games;
    private readonly JitFlow _jit;
    private readonly TimeProvider _time;
    private readonly INavigator _navigator;
    private readonly TitleId _title;
    private readonly Action _end;
    private readonly CancellationTokenSource _left = new();
    private readonly ShelfMenuItem _continue;
    private readonly ShelfMenuItem _tryAgain;
    private readonly ShelfMenuItem _moreHelp;
    private readonly ShelfMenuItem _close;
    private bool _opensByItself;
    private bool _asked;
    private bool _launched;

    // From when the bound counts: the answer to the opening, or a later return of the app. Null while no answer is in.
    private long? _since;

    // Whether that bound ran out since the last request. It stays so while the player is away to see to the
    // connection, as the sheet then asks, so that the button for another try is there on the return.
    private bool _ranOut;

    internal PreparationViewModel(
        AppServices services,
        GameServices games,
        TimeProvider time,
        INavigator navigator,
        TitleId title,
        bool workedBefore,
        Action end)
        : base(services.Log)
    {
        _services = services;
        _games = games;
        _jit = services.Jit;
        _time = time;
        _navigator = navigator;
        _title = title;
        _end = end;
        _opensByItself = workedBefore && _jit.Status is { State: JitState.NotDebugged };
        _continue = new(PreparationTexts.Continue, AskCommand);
        _tryAgain = new(PreparationTexts.TryAgain, AskCommand);
        _moreHelp = new(PreparationTexts.MoreHelp, ShowHelpCommand);
        _close = new(AboutTexts.CloseApp, new RelayCommand(games.CloseApp));
        Later = new(PreparationTexts.Later, LeaveCommand);
        Update();
    }

    /// <inheritdoc/>
    public override string Header => PreparationTexts.Header;

    /// <summary>Gets where the preparation stands.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWaiting))]
    public partial PreparationStep Step { get; private set; }

    /// <summary>Gets the heading of the step.</summary>
    [ObservableProperty]
    public partial string Heading { get; private set; } = string.Empty;

    /// <summary>Gets the sentences of the step.</summary>
    [ObservableProperty]
    public partial string Text { get; private set; } = string.Empty;

    /// <summary>Gets whether the sheet waits for something: show a progress indicator.</summary>
    public bool IsWaiting => Step is PreparationStep.Waits or PreparationStep.Works;

    /// <summary>Gets the main button of the step, or null.</summary>
    [ObservableProperty]
    public partial ShelfMenuItem? MainButton { get; private set; }

    /// <summary>Gets the other button of the step, or null.</summary>
    [ObservableProperty]
    public partial ShelfMenuItem? SecondButton { get; private set; }

    /// <summary>Gets the button that leaves the sheet at any step.</summary>
    public ShelfMenuItem Later { get; }

    private bool IsActive => _services.Presence is not { Current: not AppPresence.Active };

    /// <inheritdoc/>
    protected override void OnShown()
    {
        _jit.Changed += OnJitChanged;
        _services.Diagnostics.Memory.Sampled += OnSampled;
        if (_services.Presence is { } presence)
        {
            presence.Changed += OnPresenceChanged;
        }

        Poll();
        Follow();
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        _jit.Changed -= OnJitChanged;
        _services.Diagnostics.Memory.Sampled -= OnSampled;
        if (_services.Presence is { } presence)
        {
            presence.Changed -= OnPresenceChanged;
        }
    }

    private void OnJitChanged(object? sender, EventArgs e) => Follow();

    private void OnSampled(object? sender, EventArgs e)
    {
        Poll();
        Follow();
    }

    private void OnPresenceChanged(object? sender, EventArgs e)
    {
        if (_since is not null && IsActive)
        {
            _since = _time.GetTimestamp();
        }

        Follow();
    }

    // As the JIT setup page does: the host reads the debugger flags only when it is told to.
    private void Poll()
    {
        if (!IsActive)
        {
            return;
        }

        if (_jit.Status is { State: JitState.NotDebugged })
        {
            _jit.NoteForeground();
        }
        else
        {
            _jit.Refresh();
        }
    }

    private void Follow()
    {
        // The helper app is opened by itself only for a player who looks at Paneport, and once.
        if (_opensByItself && IsActive)
        {
            _opensByItself = false;
            if (_jit.Status is { State: JitState.NotDebugged })
            {
                _ = AskAsync();
            }
        }

        // A game takes the whole screen, so it waits until the player is back from the helper app.
        if (!_launched && IsActive && _jit.Status is { State: JitState.Ready })
        {
            _launched = true;
            _ = StartGameAsync();
        }

        Update();
    }

    private void Update()
    {
        var step = _jit.Opening ? PreparationStep.Waits : _jit.Status?.State switch
        {
            JitState.DebuggerAttached or JitState.Requesting or JitState.WaitingDetach
                or JitState.Verifying or JitState.Ready => PreparationStep.Works,
            JitState.Failed => PreparationStep.Failed,
            _ when _opensByItself => PreparationStep.Waits,
            _ when !_asked => PreparationStep.Asks,
            _ when _jit.OpenFailed => PreparationStep.NotOpened,
            _ when _ranOut || (_since is { } since && IsActive && _time.GetElapsedTime(since) >= s_connectBound) =>
                PreparationStep.NotConnected,
            _ => PreparationStep.Waits,
        };
        _ranOut |= step == PreparationStep.NotConnected;

        (Heading, Text, MainButton, SecondButton) = step switch
        {
            PreparationStep.Asks => (PreparationTexts.Header, PreparationTexts.AsksText, _continue, null),
            PreparationStep.Waits => (PreparationTexts.Header, PreparationTexts.WaitsText, null, null),
            PreparationStep.Works => (PreparationTexts.WorksHeading, PreparationTexts.WorksText, null, null),
            PreparationStep.NotOpened =>
                (PreparationTexts.NotOpenedHeading, PreparationTexts.NotOpenedText, _tryAgain, _moreHelp),
            PreparationStep.NotConnected =>
                (PreparationTexts.NotConnectedHeading, PreparationTexts.NotConnectedText, _tryAgain, _moreHelp),
            _ => (PreparationTexts.FailedHeading, PreparationTexts.FailedText, _close, (ShelfMenuItem?)_moreHelp),
        };
        Step = step;
    }

    // Saves that the preparation works on this phone, then launches the sheet's title and ends the sheet
    // once the game is on its way, or does not come.
    private async Task StartGameAsync()
    {
        try
        {
            await _services.Settings.UpdateAsync(saved => saved with { PreparationWorked = true }, CancellationToken.None);
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(PreparationViewModel), $"Saving that the preparation works failed with {exception.GetType().Name}.");
        }

        if (_left.IsCancellationRequested)
        {
            return;
        }

        var controller = _games.Controller;
        controller.PropertyChanged += OnControllerChanged;
        try
        {
            await controller.LaunchAsync(_title, _left.Token);
        }
        catch (OperationCanceledException) when (_left.IsCancellationRequested)
        {
            return;
        }
        finally
        {
            controller.PropertyChanged -= OnControllerChanged;
        }

        _end();
    }

    private void OnControllerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GameSessionController.Phase)
            && _games.Controller.Phase is not (GameLaunchPhase.Idle or GameLaunchPhase.Checking or GameLaunchPhase.Preparing))
        {
            _end();
        }
    }

    [RelayCommand]
    private async Task AskAsync()
    {
        _asked = true;
        _since = null;
        _ranOut = false;
        await _jit.EnableAsync();
        _since = _time.GetTimestamp();
        Update();
    }

    [RelayCommand]
    private Task ShowHelpAsync(CancellationToken cancellationToken) =>
        _navigator.PushAsync(new HelpPageViewModel(Log), cancellationToken);

    [RelayCommand]
    private void Leave()
    {
        _left.Cancel();
        _games.Controller.ForgetWaitingLaunch();
        _end();
    }
}
