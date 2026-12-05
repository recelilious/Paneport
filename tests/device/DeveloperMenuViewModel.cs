// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Logging;
using Paneport.Core.ViewModels;

namespace Paneport.DeviceTest;

// The developer menu, the page of the Developer section: the build and the device (L2 steps 1 and
// 2), and one entry per developer page, each of which opens on top of the menu.
internal sealed partial class DeveloperMenuViewModel : PageViewModel
{
    private const string LogSource = "DeveloperMenu";

    private readonly INavigator _navigator;
    private readonly Func<string>? _readBuildAndDevice;

    public DeveloperMenuViewModel(
        INavigator navigator, IReadOnlyList<DeveloperEntry> entries, ILog log, Func<string>? readBuildAndDevice = null)
        : base(log)
    {
        _navigator = navigator;
        _readBuildAndDevice = readBuildAndDevice;
        Entries = entries;
    }

    public override string Header => "Developer";

    // Whether the menu shows the build and the device above its entries.
    public bool ShowsBuildAndDevice => _readBuildAndDevice is not null;

    // The build and the device as lines of text, as they were last read.
    [ObservableProperty]
    public partial string? BuildAndDevice { get; private set; }

    public IReadOnlyList<DeveloperEntry> Entries { get; }

    // Reads the build and the device again and gives the text. The menu does it when it is shown and
    // at each copy, since the memory limit can reach the Game Mode level after launch (C-0005
    // section 2).
    public string? RefreshBuildAndDevice() => BuildAndDevice = _readBuildAndDevice?.Invoke();

    protected override void OnShown() => RefreshBuildAndDevice();

    // A page that cannot be made shows why instead of ending the app, which would leave a tester with
    // nothing to report.
    [RelayCommand]
    private Task OpenAsync(DeveloperEntry? entry, CancellationToken cancellationToken)
    {
        if (entry is null)
        {
            return Task.CompletedTask;
        }

        PageViewModel page;
        try
        {
            page = entry.Create();
        }
        catch (Exception exception)
        {
            var report = ExceptionReport.Describe(exception);
            Log.Write(LogLevel.Error, LogSource, $"The page \"{entry.Title}\" could not be made: {report}");
            page = new DeveloperToolViewModel(entry.Title, "This page could not be made. Copy the text below into the record.", [], Log, "FAIL: " + report);
        }

        return _navigator.PushAsync(page, cancellationToken);
    }
}
