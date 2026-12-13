// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.ViewModels;

namespace Paneport.DeviceTest;

// The line over the game view during a run (S5.0.1): the run watch's status text and the button
// that ends the program, which is the console's own Terminate command. It follows the watch from
// its construction until Dispose. Made with the CommunityToolkit.Mvvm generators (C-0010 section 2).
internal sealed partial class RunStatusViewModel : ObservableObject, IDisposable
{
    private readonly RunWatch _watch;

    public RunStatusViewModel(RunWatch watch, ConsoleViewModel console)
    {
        ArgumentNullException.ThrowIfNull(watch);
        ArgumentNullException.ThrowIfNull(console);
        _watch = watch;
        EndProgramCommand = console.TerminateCommand;
        Text = watch.StatusText;
        watch.Changed += OnChanged;
    }

    // The status line, which the watch makes.
    [ObservableProperty]
    public partial string Text { get; private set; }

    // Ends the program that runs; it can run only while the console knows a process.
    public IRelayCommand EndProgramCommand { get; }

    public void Dispose() => _watch.Changed -= OnChanged;

    private void OnChanged(object? sender, EventArgs e) => Text = _watch.StatusText;
}
