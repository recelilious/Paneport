// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Logging;
using Paneport.Core.ViewModels;

namespace Paneport.DeviceTest;

// A developer page: a description, a button per action, and the result of the last action. An
// action that fails shows its exception's type and message, which on these pages come from the
// host or the keychain and hold no path or secret. Made with the CommunityToolkit.Mvvm
// generators, as every view model is (C-0010 section 2).
internal sealed partial class DeveloperToolViewModel : PageViewModel
{
    public DeveloperToolViewModel(string header, string description, IReadOnlyList<DeveloperAction> actions, ILog log, string result = "No result yet.")
        : base(log)
    {
        Result = result;
        Header = header;
        Description = description;
        Actions = actions;
    }

    public override string Header { get; }

    public string Description { get; }

    public IReadOnlyList<DeveloperAction> Actions { get; }

    [ObservableProperty]
    public partial string Result { get; private set; }

    // For an action that takes minutes and has something to show on the way. Called on the UI thread.
    public void ShowProgress(string text) => Result = text;

    [RelayCommand]
    private async Task RunAsync(DeveloperAction? action, CancellationToken cancellationToken)
    {
        if (action is null)
        {
            return;
        }

        try
        {
            Result = await action.Run(cancellationToken);
            Log.Write(LogLevel.Information, Header, $"{action.Label}: done.");
        }
        catch (Exception exception)
        {
            // The type only: the message may hold a local path, and testers share screenshots.
            Result = $"FAIL: {exception.GetType().Name}";
            Log.Write(LogLevel.Warning, Header, $"{action.Label} failed with {exception.GetType().Name}.");
        }
    }
}
