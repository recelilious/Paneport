// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Dock;
using Paneport.Core.Logging;
using Paneport.Core.ViewModels;

namespace Paneport.DeviceTest;

// The page of the first try and of its later rounds, one for the life of the app like the try
// itself, so that it shows a try that goes on or ended while the tester looked elsewhere.
internal sealed partial class DockTryViewModel : PageViewModel
{
    public const string Description =
        "Loads Valve's client library once in this launch's one Windows session, gets a client object from it and shuts it down. "
        + "It runs only without a Steam sign-in, right after Paneport was opened. One tap downloads the candidate's packages from Valve, checks and unpacks them, and runs the try.";

    public const string SecondRoundHeader = "Round 2: a session without an account";

    // Stands right above the button of the second round. The tap below it is the decision that it names.
    public const string SecondRoundConsent =
        "This round runs a session of Valve's client in which nobody signs in. No account and no token are used. "
        + "Valve's client may contact Valve's servers in it by itself. Starting the round is your decision to allow that. "
        + "Its Windows files are made for this round alone and deleted afterwards.";

    public const string ThirdRoundHeader = "Round 3: signing in with your account";

    // The gate of round 3 asks for the opposite of that of the rounds before it, which looks like a
    // contradiction without this line.
    public const string ThirdRoundOrder =
        "Rounds 1 and 2 run signed out, and round 3 signed in, each in a launch of its own.";

    public const string ThirdRoundAgreement = "I agree to sign in with my account in this try";

    public DockTryViewModel(DockTry run, ILog log)
        : base(log)
    {
        Run = run;
        run.PropertyChanged += (_, _) =>
        {
            StartCommand.NotifyCanExecuteChanged();
            StartSecondRoundCommand.NotifyCanExecuteChanged();
            StartThirdRoundCommand.NotifyCanExecuteChanged();
            StopCommand.NotifyCanExecuteChanged();
        };
    }

    public override string Header => "Dock first try";

    public DockTry Run { get; }

    private bool CanStart => Run.CanStart;

    private bool CanStartSecondRound => Run.CanStartSecondRound;

    private bool CanStartThirdRound => Run.CanStartThirdRound;

    private bool CanStop => Run.IsRunning;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task StartAsync() => Run.StartAsync();

    [RelayCommand(CanExecute = nameof(CanStartSecondRound))]
    private Task StartSecondRoundAsync() => Run.StartSecondRoundAsync();

    [RelayCommand(CanExecute = nameof(CanStartThirdRound))]
    private Task StartThirdRoundAsync() => Run.StartThirdRoundAsync();

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop() => Run.Stop();
}
