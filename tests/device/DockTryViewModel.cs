// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Dock;
using Paneport.Core.Logging;
using Paneport.Core.ViewModels;

namespace Paneport.DeviceTest;

// The page of the first try, one for the life of the app like the try itself, so that it shows a try that
// goes on or ended while the tester looked elsewhere.
internal sealed partial class DockTryViewModel : PageViewModel
{
    public const string Description =
        "Loads Valve's client library once in this launch's one Windows session, gets a client object from it and shuts it down. "
        + "It runs only without a Steam sign-in, right after Paneport was opened. One tap downloads the candidate's packages from Valve, checks and unpacks them, and runs the try.";

    public DockTryViewModel(DockTry run, ILog log)
        : base(log)
    {
        Run = run;
        run.PropertyChanged += (_, _) =>
        {
            StartCommand.NotifyCanExecuteChanged();
            StopCommand.NotifyCanExecuteChanged();
        };
    }

    public override string Header => "Dock first try";

    public DockTry Run { get; }

    private bool CanStart => Run.CanStart;

    private bool CanStop => Run.IsRunning;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task StartAsync() => Run.StartAsync();

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop() => Run.Stop();
}
