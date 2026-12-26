// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The frame of the native pages (<c>docs/design/native-pages.md</c> section 3): the tabs with their
/// pages, the download strip and the ways from one tab to another. Everything runs on the UI thread.
/// </summary>
public sealed partial class FrameViewModel : ObservableObject
{
    private readonly ILog _log;
    private bool _shown;

    /// <summary>Creates the hidden frame on the library tab.</summary>
    /// <param name="services">The services of the running app.</param>
    /// <param name="dispatcher">Brings changes from other threads to the UI thread.</param>
    /// <param name="time">The clock and the time zone of the words on the last play.</param>
    /// <param name="developerPage">The page of the test programs, or null where the head has none.</param>
    public FrameViewModel(
        AppServices services,
        IUiDispatcher dispatcher,
        TimeProvider time,
        Func<INavigator, PageViewModel>? developerPage = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(time);
        var log = _log = services.Log;
        PageViewModel jitSetup() =>
            new JitSetupViewModel(services.Jit, services.Diagnostics.Device, services.Diagnostics.Memory, log);
        var developer = new DeveloperMode(services.Settings, log);
        var catalog = new ShelfCatalog(
            services, dispatcher, time, () => SelectedPages, ShowDownloads, jitSetup, developer);
        Shelf = new ShelfViewModel(catalog, services, dispatcher, () => ShowSearch(ShelfScope.NotDownloaded), jitSetup);
        Search = new ShelfSearchViewModel(catalog, log);
        Strip = new DownloadStripViewModel(services.SteamLibrary, ShowDownloads);

        // A page gets its own tab's stack, which does not exist before the page.
        PageStack? settings = null;
        var settingsNavigator = new LateNavigator(() => settings!);
        var downloads = new PageStack(
            services.SteamLibrary is { } steam
                ? new DownloadsPageViewModel(
                    catalog, services, steam, dispatcher, () => ShowSearch(ShelfScope.NotDownloaded))
                : new ComingSoonViewModel(() => DownloadTexts.Header, log),
            log);
        var settingsPage = new SettingsViewModel(
            services.Settings,
            services.Steam,
            services.Jit,
            services.Diagnostics,
            settingsNavigator,
            log,
            services.SteamLibrary,
            services.About,
            services.SaveExporter,
            services.InputCheck);
        settings = new PageStack(
            new SettingsPageViewModel(
                settingsPage,
                developer,
                services.About.Notices,
                () => new DeveloperPageViewModel(developer, services, settingsNavigator, developerPage),
                settingsNavigator,
                dispatcher,
                time,
                log),
            log);
        Tabs =
        [
            new(FrameTabKind.Library, new PageStack(Shelf, log)),
            new(FrameTabKind.Downloads, downloads),
            new(FrameTabKind.Files, new PageStack(new ComingSoonViewModel(() => ShelfTexts.Files, log), log)),
            new(FrameTabKind.Settings, settings),
            new(FrameTabKind.Search, new PageStack(Search, log)),
        ];
        Tabs[(int)FrameTabKind.Library].Pages.TopChanged += (_, _) => OnPropertyChanged(nameof(ShowsStrip));
    }

    /// <summary>Gets the tabs, in the order of <see cref="FrameTabKind"/>.</summary>
    public IReadOnlyList<FrameTab> Tabs { get; }

    /// <summary>Gets the selected tab; UIKit follows it, and calls <see cref="SelectAsync"/> for the player's tap.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsStrip))]
    public partial FrameTabKind SelectedTab { get; private set; }

    /// <summary>Gets whether the shelf itself is on the screen, the only page that the download strip is for.</summary>
    public bool ShowsStrip => SelectedTab == FrameTabKind.Library && ReferenceEquals(SelectedPages.Top, Shelf);

    /// <summary>Gets the pages of the selected tab.</summary>
    public PageStack SelectedPages => Tabs[(int)SelectedTab].Pages;

    /// <summary>Gets the shelf, the first page of the library tab.</summary>
    public ShelfViewModel Shelf { get; }

    /// <summary>Gets the search, the first page of its tab.</summary>
    public ShelfSearchViewModel Search { get; }

    /// <summary>Gets the download strip of the library tab.</summary>
    public DownloadStripViewModel Strip { get; }

    /// <summary>Tells the frame that it is on the screen.</summary>
    /// <returns>A task that completes when the selected tab's first page has loaded, where this is its first showing.</returns>
    public Task ShowAsync()
    {
        _shown = true;
        if (SelectedTab == FrameTabKind.Library)
        {
            Strip.Show();
        }

        return SelectedPages.ShowAsync();
    }

    /// <summary>Tells the frame that it left the screen.</summary>
    public void Hide()
    {
        _shown = false;
        Strip.Hide();
        SelectedPages.Hide();
    }

    /// <summary>Selects a tab.</summary>
    /// <param name="tab">The tab.</param>
    /// <returns>A task that completes when its first page has loaded, where this is its first showing.</returns>
    public Task SelectAsync(FrameTabKind tab)
    {
        if (tab == SelectedTab)
        {
            return Task.CompletedTask;
        }

        if (_shown)
        {
            SelectedPages.Hide();
            Strip.Hide();
        }

        SelectedTab = tab;
        _log.Write(LogLevel.Information, nameof(FrameViewModel), $"Selected the tab {tab}.");
        return _shown ? ShowAsync() : Task.CompletedTask;
    }

    // A percentage and the strip lead to the list of the downloads.
    private void ShowDownloads()
    {
        Tabs[(int)FrameTabKind.Downloads].Pages.GoToRoot();
        _ = SelectAsync(FrameTabKind.Downloads);
    }

    private void ShowSearch(ShelfScope scope)
    {
        Search.Text = string.Empty;
        Search.Scope = scope;
        Tabs[(int)FrameTabKind.Search].Pages.GoToRoot();
        _ = SelectAsync(FrameTabKind.Search);
    }

    private sealed class LateNavigator(Func<INavigator> navigator) : INavigator
    {
        public Task PushAsync(PageViewModel page, CancellationToken cancellationToken) =>
            navigator().PushAsync(page, cancellationToken);

        public void GoBackFrom(PageViewModel page) => navigator().GoBackFrom(page);
    }
}
