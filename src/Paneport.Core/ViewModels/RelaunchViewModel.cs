// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The prompt that covers the shell once the session of this run has ended (decision D9): how it
/// ended, and a button that ends the app, after which the user opens it again.
/// </summary>
public sealed partial class RelaunchViewModel : ObservableObject
{
    private readonly SessionMonitor _monitor;
    private readonly IAppExit _exit;

    /// <summary>Creates the prompt.</summary>
    /// <param name="message">How the session ended.</param>
    /// <param name="notice">What else to tell of the session, or null.</param>
    /// <param name="monitor">The session's record, which gets its end before the app ends.</param>
    /// <param name="exit">Ends the app.</param>
    public RelaunchViewModel(string message, string? notice, SessionMonitor monitor, IAppExit exit)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(exit);
        Message = message;
        Notice = notice;
        _monitor = monitor;
        _exit = exit;
    }

    /// <summary>Gets how the session ended.</summary>
    public string Message { get; }

    /// <summary>
    /// Gets or sets what else to tell of the session, or null. It can become known while the prompt is
    /// already shown (<see cref="GameSessionController.Notice"/>).
    /// </summary>
    [ObservableProperty]
    public partial string? Notice { get; set; }

    /// <summary>Gets what the user does before the next game, which has nothing to do with how this one ended.</summary>
    public string Instruction { get; } =
        "Close Paneport and open it again. It needs this after every game, also when nothing went wrong. The last session can then be exported from the Library.";

    [RelayCommand]
    private void ClosePaneport()
    {
        // The record may still wait for last lines that a session whose stop failed never brings.
        _monitor.Dispose();
        _exit.EndApp();
    }
}
