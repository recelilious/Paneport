// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Diagnostics;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The Library page: the titles in the library, each of which opens its Title details page. With a
/// Steam library it lists the imported and the Steam titles together, with a search box, a filter,
/// the state of the sync and a button for the downloads.
/// </summary>
/// <remarks>
/// The list holds up to thousands of rows, so it keeps one row per title and changes the rows in
/// place: a download's progress changes the text of one row and no more, and a change of the set
/// inserts or removes rows where they are.
/// </remarks>
public sealed partial class LibraryViewModel : PageViewModel
{
    // The most single changes to the list before it takes the whole new content at once.
    private const int MaxSingleChanges = 100;
    private static readonly TimeSpan s_clockPeriod = TimeSpan.FromMinutes(1);

    private static readonly HashSet<string> s_otherTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "tool", "music", "video", "series", "dlc", "hardware", "config", "driver", "mod", "advertising",
    };

    private readonly ILibraryService _library;
    private readonly INavigator _navigator;
    private readonly GameServices? _games;
    private readonly CrashRecordStore? _crashRecords;
    private readonly Func<PageViewModel>? _jitSetup;
    private readonly SteamLibraryServices? _steam;
    private readonly ISteamService? _steamService;
    private readonly SteamFollower? _follower;
    private ITimer? _clock;
    private readonly Dictionary<TitleId, Row> _rows = [];
    private IReadOnlyList<Title> _local = [];
    private long _generation;
    private bool _loaded;

    /// <summary>Creates the page.</summary>
    /// <param name="library">The library's titles.</param>
    /// <param name="navigator">Opens a title's page.</param>
    /// <param name="log">The log.</param>
    /// <param name="games">The services of the games, or null where there are none.</param>
    /// <param name="crashRecords">The previous run's crash record, or null where there is none.</param>
    /// <param name="jitSetup">Makes the JIT setup page, which a title's page offers.</param>
    /// <param name="steamLibrary">The Steam library, or null where the page shows imported titles only.</param>
    /// <param name="steamService">The Steam service, which the sign-in line follows; required with <paramref name="steamLibrary"/>.</param>
    public LibraryViewModel(
        ILibraryService library,
        INavigator navigator,
        ILog log,
        GameServices? games = null,
        CrashRecordStore? crashRecords = null,
        Func<PageViewModel>? jitSetup = null,
        SteamLibraryServices? steamLibrary = null,
        ISteamService? steamService = null)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(navigator);
        if (steamLibrary is not null)
        {
            ArgumentNullException.ThrowIfNull(steamService);
        }

        _library = library;
        _navigator = navigator;
        _games = games;
        _crashRecords = crashRecords;
        _jitSetup = jitSetup;
        _steam = steamLibrary;
        _steamService = steamService;
        Filters = [.. Enum.GetValues<LibraryFilter>().Select(filter => new LibraryFilterOption(filter))];
        Filters[0].IsSelected = true;
        if (_steam is not null)
        {
            _follower = new SteamFollower(_steam.Dispatcher, Refresh);
            Refresh();
        }
    }

    /// <summary>Gets whether this build imports games.</summary>
    public bool CanAddGames => _games is not null;

    /// <summary>Gets whether the page shows the Steam library, with its line, search box, filter and downloads.</summary>
    public bool HasSteam => _steam is not null;

    /// <summary>
    /// Gets the word that the previous launch left a crash record, or an empty text. It is said once.
    /// </summary>
    [ObservableProperty]
    public partial string CrashNotice { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the word that the last session of an earlier run stopped without an end, or an empty text. It
    /// is said once, and not beside <see cref="CrashNotice"/>, which says more.
    /// </summary>
    [ObservableProperty]
    public partial string SessionNotice { get; private set; } = string.Empty;

    /// <summary>Gets what the latest export says, or an empty text.</summary>
    [ObservableProperty]
    public partial string ExportStatus { get; private set; } = string.Empty;

    /// <summary>Gets whether the page offers an export, which a build with games does also before a session.</summary>
    [ObservableProperty]
    public partial bool CanExport { get; private set; }

    /// <summary>Gets what the page says of the Steam sign-in and the sync, or an empty text.</summary>
    [ObservableProperty]
    public partial string SteamLine { get; private set; } = string.Empty;

    /// <summary>Gets whether the line offers the sign-in.</summary>
    [ObservableProperty]
    public partial bool CanSignIn { get; private set; }

    /// <summary>Gets whether the line offers to read the list from Steam again.</summary>
    [ObservableProperty]
    public partial bool CanRefresh { get; private set; }

    /// <summary>Gets whether the line offers to connect to Steam again, after Paneport gave up.</summary>
    [ObservableProperty]
    public partial bool CanRetry { get; private set; }

    /// <summary>Gets the text of the button that opens the Downloads page, or an empty text when there is no download.</summary>
    [ObservableProperty]
    public partial string DownloadsLine { get; private set; } = string.Empty;

    /// <summary>Gets whether there is a download to show.</summary>
    [ObservableProperty]
    public partial bool HasDownloads { get; private set; }

    /// <summary>Gets or sets the text that the titles' names must contain.</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>Gets what the page says when the list is empty, or an empty text.</summary>
    [ObservableProperty]
    public partial string EmptyText { get; private set; } = string.Empty;

    /// <summary>Gets the page's heading.</summary>
    public override string Header => "Library";

    /// <summary>Gets the choices of the filter, in order, one of which is selected.</summary>
    public IReadOnlyList<LibraryFilterOption> Filters { get; }

    /// <summary>Gets the filter that is on.</summary>
    public LibraryFilter Filter => Filters.Single(option => option.IsSelected).Filter;

    /// <summary>Gets the titles, sorted by name.</summary>
    public RangeObservableCollection<TitleViewModel> Titles { get; } = [];

    /// <inheritdoc />
    protected override async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var titles = await _library.GetTitlesAsync(cancellationToken);

        // The Steam library lists its own titles, so a source that lists both gives its local ones only.
        _local = _steam is null ? titles : [.. titles.Where(title => title.Id.Source == TitleSource.Local)];
        _loaded = true;
        Rebuild();

        Log.Write(
            LogLevel.Information,
            nameof(LibraryViewModel),
            string.Create(CultureInfo.InvariantCulture, $"Listed {Titles.Count} titles."));
        CanExport = _games is not null;

        // The look counts as the word on that session also when the crash record tells of its end.
        var unfinished = _games is null ? null : await _games.Records.TakeUnfinishedAsync(cancellationToken);
        if (_crashRecords is { NoticeDue: true })
        {
            CrashNotice = "The previous run of Paneport ended in a crash. Diagnostics shows what it recorded.";
            await _crashRecords.MarkNoticedAsync(cancellationToken);
        }
        else if (unfinished is not null)
        {
            SessionNotice = Describe(unfinished);
        }
    }

    // It names no cause, since the record holds none.
    private static string Describe(UnfinishedSession session)
    {
        var memory = session is { FootprintMiB: { } footprint, LimitMiB: { } limit }
            ? string.Create(CultureInfo.InvariantCulture, $" At the last reading Paneport used {footprint} of {limit} MB of memory.")
            : string.Empty;
        return $"The last game session stopped without an end.{memory} \"Export the last session\" holds more.";
    }

    // A page that the shell returns to lists the titles again, since one may have been added or
    // removed, and follows the Steam library while it is shown.
    /// <inheritdoc/>
    protected override void OnShown()
    {
        if (_steam is not null && _follower is not null)
        {
            _follower.Activate();
            _steam.Library.Changed += _follower.Handler;
            _steamService!.StatusChanged += _follower.Handler;
            // "Updated 5 minutes ago" follows the clock while the page is shown. The timer ticks
            // on any thread, so it goes through the follower like every other change.
            var follower = _follower;
            _clock = _steam.Time.CreateTimer(_ => follower.Handler(this, EventArgs.Empty), null, s_clockPeriod, s_clockPeriod);
            Refresh();
        }

        if (_loaded && _games is not null)
        {
            _ = LoadAsync(CancellationToken.None);
        }
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        if (_steam is not null && _follower is not null)
        {
            _follower.Deactivate();
            _steam.Library.Changed -= _follower.Handler;
            _steamService!.StatusChanged -= _follower.Handler;
            _clock?.Dispose();
            _clock = null;
        }
    }

    partial void OnSearchTextChanged(string value) => Rebuild();

    /// <summary>Opens the Title details page of a title.</summary>
    /// <param name="title">The title to open.</param>
    /// <param name="cancellationToken">Cancels the page's load.</param>
    /// <returns>A task that completes when the page is shown.</returns>
    [RelayCommand]
    private Task OpenTitleAsync(TitleViewModel title, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(title);
        if (_steam is not null && title.Title.Id.SteamAppId is { } appId)
        {
            return _navigator.PushAsync(new SteamTitleDetailsViewModel(appId, title.Name, _steam, Log, _navigator, _jitSetup), cancellationToken);
        }

        return _navigator.PushAsync(
            new TitleDetailsViewModel(title, Log, _games, _navigator, _jitSetup), cancellationToken);
    }

    [RelayCommand]
    private Task AddGameAsync(CancellationToken cancellationToken) =>
        _games is null
            ? Task.CompletedTask
            : _navigator.PushAsync(new ImportViewModel(_games, _navigator, Log, _jitSetup), cancellationToken);

    [RelayCommand]
    private async Task ExportSessionAsync(CancellationToken cancellationToken)
    {
        if (_games is not null)
        {
            ExportStatus = await _games.ShareLatestRecordAsync(cancellationToken);
        }
    }

    [RelayCommand]
    private Task SignInAsync(CancellationToken cancellationToken) =>
        _steam is null
            ? Task.CompletedTask
            : _navigator.PushAsync(new SignInViewModel(_steamService!, _steam.Dispatcher, _navigator, Log), cancellationToken);

    [RelayCommand]
    private Task OpenDownloadsAsync(CancellationToken cancellationToken) =>
        _steam is null
            ? Task.CompletedTask
            : _navigator.PushAsync(new DownloadsViewModel(_steam, _navigator, Log, _jitSetup), cancellationToken);

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (_steam is null)
        {
            return;
        }

        try
        {
            await _steam.Library.SyncAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            // The library reports a failed sync in its state; anything else is logged by type.
            Log.Write(LogLevel.Warning, nameof(LibraryViewModel), $"Reading the library failed with {exception.GetType().Name}.");
        }
    }

    // Logs on again with the saved sign-in. The service's state says how it went.
    [RelayCommand]
    private async Task RetryAsync()
    {
        if (_steamService is null)
        {
            return;
        }

        try
        {
            _ = await _steamService.ResumeAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(LibraryViewModel), $"Connecting to Steam failed with {exception.GetType().Name}.");
        }
    }

    [RelayCommand]
    private void ChooseFilter(LibraryFilterOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        foreach (var candidate in Filters)
        {
            candidate.IsSelected = ReferenceEquals(candidate, option);
        }

        OnPropertyChanged(nameof(Filter));
        Rebuild();
    }

    // Reads the state of the Steam library and the Steam service afresh. It runs on the UI thread.
    private void Refresh()
    {
        if (_steam is null)
        {
            return;
        }

        var state = _steam.Library.State;
        ShowSteamLine(state);
        ShowDownloads(state);
        Rebuild();
    }

    private void ShowSteamLine(SteamLibraryState state)
    {
        var status = _steamService!.Status;
        var signedIn = _steamService.SignInState == SteamSignInState.SignedIn;
        CanSignIn = false;
        CanRefresh = false;
        CanRetry = false;
        if (!signedIn)
        {
            if (status.State == SteamSessionState.Offline)
            {
                SteamLine = "Paneport cannot reach Steam. The list may be out of date.";
                CanRetry = true;
            }
            else if (status.SignInSaved == true && status.State != SteamSessionState.SigningOut)
            {
                SteamLine = "Connecting to Steam";
            }
            else
            {
                SteamLine = "Sign in to Steam to install your games.";
                CanSignIn = true;
            }

            return;
        }

        if (state.IsSyncing)
        {
            SteamLine = "Reading your library from Steam";
            return;
        }

        CanRefresh = true;
        if (state.SyncProblem is { Length: > 0 } problem)
        {
            SteamLine = problem + " The list may be out of date.";
        }
        else if (state.SyncedAt is { } syncedAt)
        {
            var updated = "Updated " + LibraryText.Ago(_steam!.Time.GetUtcNow() - syncedAt);
            SteamLine = state.SyncGap is { Length: > 0 } gap ? $"{updated}. {gap}" : updated;
        }
        else
        {
            SteamLine = "Your library has not been read from Steam yet.";
        }
    }

    private void ShowDownloads(SteamLibraryState state)
    {
        var downloads = state.Downloads;
        HasDownloads = downloads.Count > 0;
        if (downloads.Count == 0)
        {
            DownloadsLine = string.Empty;
            return;
        }

        if (downloads.FirstOrDefault(download => download.Status == InstallStatus.Downloading) is { } active)
        {
            DownloadsLine = string.Create(CultureInfo.InvariantCulture, $"Downloading {active.Name}, {LibraryText.Percent(active.Progress)}%");
            return;
        }

        var (status, word) = downloads.Any(download => download.Status == InstallStatus.Queued)
            ? (InstallStatus.Queued, "waiting")
            : downloads.Any(download => download.Status == InstallStatus.Paused)
                ? (InstallStatus.Paused, "paused")
                : (InstallStatus.Failed, "failed");
        var count = downloads.Count(download => download.Status == status);
        DownloadsLine = string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? "download" : "downloads")} {word}");
    }

    // Brings the rows in line with the titles that pass the filter and the search. A row that stays
    // keeps its place and its object; only its text changes.
    private void Rebuild()
    {
        var generation = ++_generation;
        var desired = new List<Row>(_local.Count + (_steam?.Library.State.Titles.Count ?? 0));
        var search = SearchText.Trim();
        foreach (var title in _local)
        {
            if (!MatchesLocal(title, search))
            {
                continue;
            }

            var row = RowFor(title.Id, title.Name, generation);
            if (row.Local != title)
            {
                row.Local = title;
                row.View.Update(title);
            }

            desired.Add(row);
        }

        if (_steam is not null)
        {
            foreach (var steamTitle in _steam.Library.State.Titles)
            {
                if (!MatchesSteam(steamTitle, search))
                {
                    continue;
                }

                var name = DisplayName(steamTitle);
                var row = RowFor(steamTitle.Id, name, generation);
                if (row.Steam != steamTitle)
                {
                    row.Steam = steamTitle;
                    row.View.Update(ToTitle(steamTitle, name), steamTitle.Size);
                }

                desired.Add(row);
            }
        }

        desired.Sort(static (left, right) => CompareRows(left, right));
        ApplyRows(desired, generation);
        ShowEmptyText(search);
    }

    private Row RowFor(TitleId id, string name, long generation)
    {
        // A row whose name changed moves, and a new object stands for it in its new place.
        if (!_rows.TryGetValue(id, out var row) || !string.Equals(row.Name, name, StringComparison.Ordinal))
        {
            row = new Row(name, new TitleViewModel(PlaceholderTitle(id, name), showsLaunchPath: _steam is null || id.Source == TitleSource.Local));
            _rows[id] = row;
        }

        row.Seen = generation;
        return row;
    }

    private void ApplyRows(List<Row> desired, long generation)
    {
        var current = Titles;
        var kept = 0;
        var removals = 0;
        foreach (var view in current)
        {
            if (IsKept(view, generation))
            {
                kept++;
            }
            else
            {
                removals++;
            }
        }

        var insertions = desired.Count - kept;
        if (removals + insertions > MaxSingleChanges)
        {
            current.ReplaceAll(desired.Select(row => row.View));
        }
        else if (removals + insertions > 0)
        {
            for (var index = current.Count - 1; index >= 0; index--)
            {
                if (!IsKept(current[index], generation))
                {
                    current.RemoveAt(index);
                }
            }

            // What is left is in the order of the desired rows, so one pass finds each gap.
            for (var index = 0; index < desired.Count; index++)
            {
                if (index >= current.Count || !ReferenceEquals(current[index], desired[index].View))
                {
                    current.Insert(index, desired[index].View);
                }
            }
        }

        foreach (var id in _rows.Where(entry => entry.Value.Seen != generation).Select(entry => entry.Key).ToList())
        {
            _rows.Remove(id);
        }
    }

    private bool IsKept(TitleViewModel view, long generation) =>
        _rows.TryGetValue(view.Title.Id, out var row) && ReferenceEquals(row.View, view) && row.Seen == generation;

    private void ShowEmptyText(string search)
    {
        // Without the Steam library the page says nothing of an empty list, as it never did.
        if (!_loaded || _steam is null || Titles.Count > 0)
        {
            EmptyText = string.Empty;
        }
        else if (search.Length > 0 || _local.Count > 0 || _steam.Library.State.Titles.Count > 0)
        {
            EmptyText = "No title matches. Change the search or the choice above.";
        }
        else if (!CanSignIn)
        {
            // Signed in, or about to be. Until the list was read, the line above says what goes on.
            var state = _steam.Library.State;
            EmptyText = CanRefresh && state is { SyncedAt: not null, SyncProblem: null or "", SyncGap: null or "" }
                ? "Your Steam library has no games that Paneport lists."
                : string.Empty;
        }
        else
        {
            EmptyText = CanAddGames
                ? "Your library is empty. Sign in to Steam to see your games, or add a game."
                : "Your library is empty. Sign in to Steam to see your games.";
        }
    }

    private bool MatchesLocal(Title title, string search) =>
        (search.Length == 0 || title.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
        && (_steam is null
            || Filter != LibraryFilter.Installed
            || title.InstallState.Status is InstallStatus.Installed or InstallStatus.UpdatePending);

    private bool MatchesSteam(SteamTitle title, string search)
    {
        if (search.Length > 0 && !DisplayName(title).Contains(search, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return Filter switch
        {
            LibraryFilter.Games => !s_otherTypes.Contains(title.Type),
            LibraryFilter.Installed => title.IsInstalled || title.Install.Status is InstallStatus.Installed or InstallStatus.UpdatePending,
            _ => true,
        };
    }

    private static int CompareRows(Row left, Row right)
    {
        var byName = string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
        return byName != 0
            ? byName
            : string.CompareOrdinal(left.View.Title.Id.ToString(), right.View.Title.Id.ToString());
    }

    private static string DisplayName(SteamTitle title) =>
        string.IsNullOrWhiteSpace(title.Name) ? string.Create(CultureInfo.InvariantCulture, $"Steam app {title.AppId}") : title.Name;

    // The title that a row shows for a Steam title. An update that Steam knows of shows as pending
    // when the library still calls the title installed.
    private static Title ToTitle(SteamTitle title, string name) =>
        new(
            title.Id,
            name,
            title.IsUpdatePending && title.Install.Status == InstallStatus.Installed ? InstallState.UpdatePending : title.Install,
            LaunchPath.Unclassified);

    private static Title PlaceholderTitle(TitleId id, string name) =>
        new(id, name, InstallState.NotInstalled, LaunchPath.Unclassified);

    // One row of the list: the object that the page shows, the state it shows, and the pass of the
    // latest rebuild that listed it.
    private sealed class Row(string name, TitleViewModel view)
    {
        public string Name { get; } = name;

        public TitleViewModel View { get; } = view;

        public SteamTitle? Steam { get; set; }

        public Title? Local { get; set; }

        public long Seen { get; set; }
    }
}
