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
    private readonly Action _close;

    /// <summary>Creates the prompt.</summary>
    /// <param name="message">How the session ended.</param>
    /// <param name="notice">What else to tell of the session, or null.</param>
    /// <param name="close">Ends the app (<see cref="GameServices.CloseApp"/>).</param>
    public RelaunchViewModel(string message, string? notice, Action close)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(close);
        Message = message;
        Notice = notice;
        _close = close;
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
    public string Instruction { get; } = AboutTexts.Relaunch;

    [RelayCommand]
    private void ClosePaneport() => _close();
}
