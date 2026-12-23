// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The prompt that covers the shell once the session of this run has ended (decision D9): how it
/// ended, and a button that ends the app, after which the user opens it again.
/// </summary>
public sealed partial class RelaunchViewModel
{
    private readonly SessionMonitor _monitor;
    private readonly IAppExit _exit;

    /// <summary>Creates the prompt.</summary>
    /// <param name="message">How the session ended.</param>
    /// <param name="monitor">The session's record, which gets its end before the app ends.</param>
    /// <param name="exit">Ends the app.</param>
    public RelaunchViewModel(string message, SessionMonitor monitor, IAppExit exit)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(monitor);
        ArgumentNullException.ThrowIfNull(exit);
        Message = message;
        _monitor = monitor;
        _exit = exit;
    }

    /// <summary>Gets how the session ended.</summary>
    public string Message { get; }

    /// <summary>Gets what the user does now.</summary>
    public string Instruction { get; } =
        "Paneport runs one game each time it is open. Close it, then open it again to play. The last session can be exported from the Library.";

    [RelayCommand]
    private void ClosePaneport()
    {
        // The record may still wait for last lines that a session whose stop failed never brings.
        _monitor.Dispose();
        _exit.EndApp();
    }
}
