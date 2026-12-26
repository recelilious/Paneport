// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Diagnostics;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Paneport.IOS;

namespace Paneport.DeviceTest;

// The overlay gate page of the developer menu (L2 steps 3 to 10, game-view-and-overlay.md section
// 8). Opening the page shows the overlay at once, once for each opening; Done returns to this page
// with the last result and a Start button. Nothing here throws out of opening: a missing
// composition, screen, Metal device or presented handler shows as text. The page lives on the UI
// thread.
internal sealed partial class OverlayGateViewModel : PageViewModel
{
    private const string LogSource = "OverlayGate";

    private readonly DiagnosticsSources _diagnostics;
    private readonly PersonalDataRedactor _redactor;
    private OverlayGateSession? _session;
    private bool _opened;
    private bool _pending;

    public OverlayGateViewModel(DiagnosticsSources diagnostics, PersonalDataRedactor redactor, ILog log)
        : base(log)
    {
        _diagnostics = diagnostics;
        _redactor = redactor;
        StartCommand = new RelayCommand(Start, CanStart);
    }

    public override string Header => "Overlay gate";

    public static string Description =>
        "Shows a moving test pattern in the game view with an Avalonia overlay over it: buttons, a stick, "
            + "semi-transparent probe panels, a frame-rate readout and a touch log. Opening this page starts "
            + "the run; Done returns here with the result. Take the screenshot for the blend check while "
            + "the overlay shows, then follow L2 steps 3 to 10.";

    public RelayCommand StartCommand { get; }

    [ObservableProperty]
    public partial string Status { get; private set; } = "Not started.";

    [ObservableProperty]
    public partial string Result { get; private set; } = "No result yet.";

    // The result of the last run that ended, for copying; null while there is none.
    public string? Summary { get; private set; }

    // Called by the page's view once it is attached, which is the opening. A second call for the
    // same opening does nothing.
    public void Open()
    {
        if (_opened)
        {
            return;
        }

        _opened = true;
        Start();
    }

    protected override void OnHidden()
    {
        // The pages go while the overlay of the run shows, this one with them, and come back after it.
        if (AppDelegate.Composition?.Screen is { IsOverlayShown: true })
        {
            return;
        }

        // The page went away (another page took its place): the next view is a new opening, and a
        // run that is still on ends.
        _opened = false;
        _session?.Stop("The page was closed.");
    }

    private bool CanStart() => _session is null && !_pending;

    private void Start()
    {
        if (!CanStart())
        {
            return;
        }

        OverlayGateSession? session = null;
        try
        {
            if (AppDelegate.Composition is not { } composition)
            {
                Status = "The app has no composition yet.";
                return;
            }

            if (composition.Screen is not { } screen)
            {
                Status = "The app has no screen yet.";
                return;
            }

            session = new OverlayGateSession(screen, _diagnostics, _redactor, Log);
            session.Ended += OnEnded;
            session.ResultReady += OnResultReady;
            if (session.Start() is { } failure)
            {
                Unsubscribe(session);
                Status = failure;
                return;
            }

            _session = session;
            Status = "Running: use the overlay, and tap Done to return here.";
            StartCommand.NotifyCanExecuteChanged();
        }
        catch (Exception exception)
        {
            if (session is not null)
            {
                Unsubscribe(session);
            }

            _session = null;
            Status = $"The overlay gate could not start ({exception.GetType().Name}).";
            Log.Write(LogLevel.Warning, LogSource, $"Starting failed with {exception.GetType().Name}.");
        }
    }

    private void Unsubscribe(OverlayGateSession session)
    {
        session.Ended -= OnEnded;
        session.ResultReady -= OnResultReady;
    }

    private void OnEnded(object? sender, string reason)
    {
        if (sender is OverlayGateSession session)
        {
            session.Ended -= OnEnded;
        }

        // The result follows once the statistics are worked out; until then Start waits.
        _session = null;
        _pending = true;
        Summary = null;
        Status = $"Ended: {reason}";
        Result = "Working out the result.";
        StartCommand.NotifyCanExecuteChanged();
    }

    private void OnResultReady(object? sender, string text)
    {
        if (sender is OverlayGateSession session)
        {
            session.ResultReady -= OnResultReady;
        }

        _pending = false;
        Summary = text;
        Result = text;
        StartCommand.NotifyCanExecuteChanged();
    }
}
