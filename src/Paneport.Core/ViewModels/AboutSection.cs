// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.About;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The About section at the end of Settings (S9.0.2): the version, Paneport's own license, the
/// notice that the app contains LGPL components with a link to the source of this version, which
/// LGPL-2.1 section 6 asks to be prominent, and the entry to the open-source licenses screen.
/// </summary>
public sealed partial class AboutSection : ObservableObject
{
    private readonly AboutSources _sources;
    private readonly INavigator _navigator;
    private readonly ILog _log;

    /// <summary>Creates the section.</summary>
    /// <param name="sources">The version, the notices and what opens the link.</param>
    /// <param name="navigator">Opens the licenses screen.</param>
    /// <param name="log">The log.</param>
    public AboutSection(AboutSources sources, INavigator navigator, ILog log)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(navigator);
        ArgumentNullException.ThrowIfNull(log);
        _sources = sources;
        _navigator = navigator;
        _log = log;
    }

    /// <summary>Gets the version, such as <c>0.1.0 (123)</c>.</summary>
    public string VersionText => _sources.Version.Text;

    /// <summary>Gets what the section says of Paneport's own license, whose text its button opens.</summary>
    public string LicenseText { get; } =
        "Paneport's own code is under the MIT license. Each component that it contains keeps its own license.";

    /// <summary>Gets the heading of the notice of the LGPL components.</summary>
    public string LgplHeading { get; } = "LGPL components";

    /// <summary>Gets the notice of the LGPL components, which LGPL-2.1 section 6 asks to be prominent.</summary>
    public string LgplText { get; } =
        "Paneport contains components under the GNU Lesser General Public License (LGPL), among them Wine, DXMT and SteamKit2. "
        + "Their license texts are under Open-source licenses. You may change them and build the app with your changes.";

    /// <summary>Gets what the section says of the link, which depends on what the link leads to.</summary>
    public string SourceText => _sources.Version.Source switch
    {
        SourceKind.Release => "Their source, with the source of this version of Paneport, is on this release's page:",
        SourceKind.Run =>
            "This is a development build. The source archives of SteamKit2 and LLVM are among the artifacts of the CI run that built it, at the link below. "
            + $"The source of Wine, DXMT and Paneport is in the repository{AtCommit}, with the forks as its submodules.",
        _ => $"The source of the components named above is not offered with this build. Paneport's own source{AtCommit} is here:",
    };

    // " at commit <first 12 digits>" when the build recorded its commit, else nothing.
    private string AtCommit => _sources.Version.ShortCommit is { } commit ? $" at commit {commit}" : string.Empty;

    /// <summary>Gets the link to the source of this version.</summary>
    public string SourceLink => _sources.Version.SourceLink;

    /// <summary>Gets whether the section can open the link; otherwise it shows it only.</summary>
    public bool CanOpenSource => _sources.Opener is not null;

    /// <summary>Gets a message for the user when the link could not be opened; otherwise null.</summary>
    [ObservableProperty]
    public partial string? OpenProblem { get; private set; }

    [RelayCommand]
    private async Task OpenSourceAsync()
    {
        if (_sources.Opener is not { } opener)
        {
            return;
        }

        OpenProblem = await opener.OpenAsync(SourceLink) ? null : "The link could not be opened. It is shown above.";
    }

    [RelayCommand]
    private Task OpenOwnLicenseAsync(CancellationToken cancellationToken) =>
        _navigator.PushAsync(new LicenseTextViewModel(PaneportLicense.Component, new PaneportLicense(), _log), cancellationToken);

    [RelayCommand]
    private Task OpenLicensesAsync(CancellationToken cancellationToken) =>
        _navigator.PushAsync(new LicensesViewModel(_sources.Notices, _navigator, _log), cancellationToken);
}
