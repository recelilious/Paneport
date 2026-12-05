// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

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

    public DeveloperMenuViewModel(
        INavigator navigator, IReadOnlyList<DeveloperEntry> entries, ILog log, string? buildAndDevice = null)
        : base(log)
    {
        _navigator = navigator;
        Entries = entries;
        BuildAndDevice = buildAndDevice;
    }

    public override string Header => "Developer";

    // The build and the device as lines of text, shown above the entries; null shows none.
    public string? BuildAndDevice { get; }

    public IReadOnlyList<DeveloperEntry> Entries { get; }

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
