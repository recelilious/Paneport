// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Core.Settings;
using Paneport.Core.Steam;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The frame of the native pages (<c>docs/design/native-pages.md</c> section 3): the tabs with their
/// pages, the download strip, the ways from one tab to another, and what comes over them all for a while.
/// Everything runs on the UI thread.
/// </summary>
public sealed partial class FrameViewModel : ObservableObject
{
    private readonly ILog _log;
    private readonly AppServices _services;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly ShelfCatalog _catalog;
    private bool _shown;
    private EventHandler? _awaitsSignIn;

    // What the settings are to hold; a save reads it when it runs.
    private volatile FirstStartProgress _firstStartProgress;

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
        var developer = new DeveloperMode(services.Settings, log);
        _services = services;
        _dispatcher = dispatcher;
        _time = time;
        var catalog = _catalog = new ShelfCatalog(
            services, dispatcher, time, () => SelectedPages, ShowDownloads, developer);
        Shelf = new ShelfViewModel(catalog, services, dispatcher, () => ShowSearch(ShelfScope.NotDownloaded));
        Search = new ShelfSearchViewModel(catalog, log);
        Strip = new DownloadStripViewModel(services.SteamLibrary, ShowDownloads);
        catalog.FirstLoaded += (_, _) => _ = DecideFirstStartAsync();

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
            services.UserDefaults,
            services.Steam,
            services.Jit,
            services.Diagnostics,
            settingsNavigator,
            log,
            services.SteamLibrary,
            services.About,
            services.SaveExporter,
            services.InputCheck,
            () => catalog.OpenGameCheck,
            services.AutomaticLocale);
        settings = new PageStack(
            new SettingsPageViewModel(
                settingsPage,
                services.SteamLibrary?.WifiOnly,
                developer,
                services.About.Notices,
                () => new DeveloperPageViewModel(developer, services, settingsNavigator, developerPage),
                () => new DefaultsPageViewModel(
                    services.UserDefaults, services.Settings, services.Games?.Controller.ScreenRefreshRate ?? 0,
                    services.PrefixNotes, settingsNavigator, log, services.PresetPages, services.AutomaticLocale),
                settingsNavigator,
                dispatcher,
                time,
                log,
                services.Games),
            log);
        List<FrameTab> tabs =
        [
            new(FrameTabKind.Library, new PageStack(Shelf, log)),
            new(FrameTabKind.Downloads, downloads),
            new(FrameTabKind.Settings, settings),
            new(FrameTabKind.Search, new PageStack(Search, log)),
        ];
        if (services is { Files: { } files, FilePages: { } filePages })
        {
            var desk = new FileDesk(files, filePages, services.UserDefaults, dispatcher, time, log)
            {
                OpenTitle = catalog.OpenAsync,
            };
            desk.Watch(services.Presence, services.Games?.Controller, services.SteamLibrary);
            PageStack? browser = null;
            browser = new PageStack(
                new FilePlacesPageViewModel(desk, new LateNavigator(() => browser!), log), log);
            tabs.Insert(2, new(FrameTabKind.Files, browser));
        }

        Tabs = tabs;
        PagesOf(FrameTabKind.Library).TopChanged += (_, _) => OnPropertyChanged(nameof(ShowsStrip));
        FollowLaunches();
        FollowGameEnd();
    }

    /// <summary>
    /// Gets the tabs, in the order of <see cref="FrameTabKind"/>. A head without a file manager has no tab for it,
    /// so a tab is found by its kind, never by its number.
    /// </summary>
    public IReadOnlyList<FrameTab> Tabs { get; }

    /// <summary>Gets the selected tab; UIKit follows it, and calls <see cref="SelectAsync"/> for the player's tap.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsStrip))]
    public partial FrameTabKind SelectedTab { get; private set; }

    /// <summary>
    /// Gets the pages of the first start, which cover the whole frame, or null. It is decided once, after the
    /// shelf has loaded.
    /// </summary>
    [ObservableProperty]
    public partial PageStack? FirstStart { get; private set; }

    /// <summary>Gets whether the shelf itself is on the screen, the only page that the download strip is for.</summary>
    public bool ShowsStrip => SelectedTab == FrameTabKind.Library && ReferenceEquals(SelectedPages.Top, Shelf);

    /// <summary>Gets the pages of the selected tab.</summary>
    public PageStack SelectedPages => PagesOf(SelectedTab);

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

        // The tab stays shown under the first start: the shelf's sheet for adding comes over both.
        var tab = SelectedPages.ShowAsync();
        var firstStart = FirstStart?.ShowAsync() ?? Task.CompletedTask;
        var preparation = Preparation?.ShowAsync() ?? ShowPreparationAsync();
        return Task.WhenAll(tab, firstStart, preparation);
    }

    /// <summary>Tells the frame that it left the screen.</summary>
    public void Hide()
    {
        _shown = false;
        Strip.Hide();
        SelectedPages.Hide();
        FirstStart?.Hide();
        Preparation?.Hide();
    }

    /// <summary>Gets the pages of a tab.</summary>
    /// <param name="kind">The tab, which the frame has.</param>
    /// <returns>Its pages.</returns>
    public PageStack PagesOf(FrameTabKind kind) => Tabs.First(tab => tab.Kind == kind).Pages;

    /// <summary>Selects a tab.</summary>
    /// <param name="tab">The tab.</param>
    /// <returns>A task that completes when its first page has loaded, where this is its first showing.</returns>
    public Task SelectAsync(FrameTabKind tab)
    {
        if (tab == SelectedTab || Tabs.All(made => made.Kind != tab))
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

    private async Task DecideFirstStartAsync()
    {
        // Without a Steam library and a way to add programs there is nothing to set up.
        if (_services.SteamLibrary is null && _services.Games is null)
        {
            return;
        }

        var progress = (await _services.Settings.LoadAsync(CancellationToken.None)).FirstStart;
        if (progress == FirstStartProgress.Begun)
        {
            ShowFirstStart();
        }
        else if (progress == FirstStartProgress.NotBegun)
        {
            // Listened to before the look, so that no answer of the service gets lost in between.
            _awaitsSignIn = (_, _) => _dispatcher.Post(DecideForNewPhone);
            _services.Steam.StatusChanged += _awaitsSignIn;
            DecideForNewPhone();
        }
    }

    // Shows the first start where nothing was set up, once it is known whether a sign-in is saved.
    private void DecideForNewPhone()
    {
        if (_awaitsSignIn is null)
        {
            return;
        }

        var saved = _services.Steam.Status.SignInSaved;

        // Programs that could not be listed may have been added.
        var setUp = _services.Steam.SignInState == SteamSignInState.SignedIn || saved == true
            || _catalog.HasTitles || _catalog.MissesPrograms;

        // Without a Steam library no service ever says, and none has to.
        if (!setUp && saved is null && _services.SteamLibrary is not null)
        {
            return;
        }

        _services.Steam.StatusChanged -= _awaitsSignIn;
        _awaitsSignIn = null;
        if (!setUp)
        {
            ShowFirstStart();
        }
    }

    private void ShowFirstStart()
    {
        // The sheet for adding belongs to the shelf, so the shelf has to be there below it.
        PagesOf(FrameTabKind.Library).GoToRoot();
        _ = SelectAsync(FrameTabKind.Library);
        PageStack? pages = null;
        pages = new PageStack(
            new FirstStartViewModel(
                _catalog,
                _services,
                _dispatcher,
                new LateNavigator(() => pages!),
                Shelf.AddFromFileCommand,
                EndFirstStart),
            _log);
        FirstStart = pages;
        _ = SaveFirstStartAsync(FirstStartProgress.Begun);
        if (_shown)
        {
            _ = pages.ShowAsync();
        }
    }

    private void EndFirstStart()
    {
        if (FirstStart is not { } pages)
        {
            return;
        }

        // It ends at the shelf. A program that was added meanwhile opened its page there.
        PagesOf(FrameTabKind.Library).GoToRoot();
        pages.Hide();
        FirstStart = null;
        _ = SaveFirstStartAsync(FirstStartProgress.Done);
    }

    private async Task SaveFirstStartAsync(FirstStartProgress progress)
    {
        _firstStartProgress = progress;
        try
        {
            await _services.Settings.UpdateAsync(
                saved => saved with { FirstStart = _firstStartProgress }, CancellationToken.None);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, nameof(FrameViewModel), $"Saving how far the first start is failed with {exception.GetType().Name}.");
        }
    }

    // A percentage and the strip lead to the list of the downloads.
    private void ShowDownloads()
    {
        PagesOf(FrameTabKind.Downloads).GoToRoot();
        _ = SelectAsync(FrameTabKind.Downloads);
    }

    private void ShowSearch(ShelfScope scope)
    {
        Search.Text = string.Empty;
        Search.Scope = scope;
        PagesOf(FrameTabKind.Search).GoToRoot();
        _ = SelectAsync(FrameTabKind.Search);
    }

    private sealed class LateNavigator(Func<INavigator> navigator) : INavigator
    {
        public Task PushAsync(PageViewModel page, CancellationToken cancellationToken) =>
            navigator().PushAsync(page, cancellationToken);

        public void GoBackFrom(PageViewModel page) => navigator().GoBackFrom(page);
    }
}
