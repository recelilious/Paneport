// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Steam;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The native shelf: the titles of Steam and the added programs in two groups
/// (<c>docs/design/native-pages.md</c> section 4). The page holds no rule; it shows these members.
/// </summary>
public sealed partial class ShelfViewModel : PageViewModel, IRefusalSource
{
    private readonly ShelfCatalog _catalog;
    private readonly AppServices _services;
    private readonly IUiDispatcher _dispatcher;
    private readonly Action _showSearch;
    private readonly Action<bool> _listener;
    private ShelfPreferences? _menuFor;
    private bool _sourceHidesAll;

    // Whether no title of the player's shows. The check program is none, so it can stand above the empty shelf's page.
    private bool _isEmpty = true;

    // The one look at what the last run left, or null before the shelf has a row.
    private Task? _lastRunLook;

    internal ShelfViewModel(
        ShelfCatalog catalog, AppServices services, IUiDispatcher dispatcher, Action showSearch)
        : base(services.Log)
    {
        _catalog = catalog;
        _services = services;
        _dispatcher = dispatcher;
        _showSearch = showSearch;
        _listener = OnCatalog;
        var add = new List<ShelfMenuItem>();
        if (services.SteamLibrary is not null)
        {
            add.Add(new(ShelfTexts.GetFromSteam, GetFromSteamCommand));
        }

        if (services.Games is not null)
        {
            add.Add(new(ShelfTexts.AddFromFile, AddFromFileCommand));
        }

        AddItems = add;
        ShowMenu();
    }

    /// <inheritdoc/>
    public override string Header => LibraryTexts.Header;

    /// <summary>
    /// Gets the line under the heading on the preparation that a game needs, or an empty text for no line. A
    /// shelf without any row has nothing to start, so it has no line. The row of the check program brings it, also
    /// where that leaves the shelf empty (<see cref="Empty"/>).
    /// </summary>
    [ObservableProperty]
    public partial string Subtitle { get; private set; } = string.Empty;

    /// <summary>Gets the groups that hold rows. It is replaced only when the rows or their order change.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ShelfGroup> Groups { get; private set; } = [];

    /// <summary>Gets whether the titles show as a list or as covers.</summary>
    [ObservableProperty]
    public partial ShelfView View { get; private set; }

    /// <summary>Gets the line on trouble with Steam, which stands after the last group, or an empty text.</summary>
    [ObservableProperty]
    public partial string TroubleText { get; private set; } = string.Empty;

    /// <summary>
    /// Gets what stands in the place of an empty shelf; null while there are rows, and until the page has loaded. The
    /// check program alone (<see cref="GameCheck"/>) leaves the shelf empty, and this stands below its row.
    /// </summary>
    [ObservableProperty]
    public partial ShelfEmptyState? Empty { get; private set; }

    /// <summary>Gets what a screen reader says for the add button.</summary>
    public string AddLabel { get; } = ShelfTexts.Add;

    /// <summary>Gets the entries of the add button's menu; the button does not show without one.</summary>
    public IReadOnlyList<ShelfMenuItem> AddItems { get; }

    /// <summary>Gets the sheet that adds a program while it is open, or null.</summary>
    [ObservableProperty]
    public partial ImportViewModel? Adding { get; private set; }

    /// <summary>Gets what a screen reader says for the menu of the view and the source.</summary>
    public string MenuLabel { get; } = ShelfTexts.ViewAndSource;

    /// <summary>Gets the sections of that menu: the view, the source and the switch for tools.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<IReadOnlyList<ShelfMenuItem>> Menu { get; private set; } = [];

    /// <inheritdoc/>
    [ObservableProperty]
    public partial string Refusal { get; private set; } = string.Empty;

    /// <inheritdoc/>
    public string RefusalTitle => _catalog.RefusalTitle;

    /// <inheritdoc/>
    public string RefusalButton { get; } = ShelfTexts.Ok;

    /// <summary>Gets the line about a last run that did not end well, or null.</summary>
    [ObservableProperty]
    public partial LastRunViewModel? LastRun { get; private set; }

    /// <inheritdoc/>
    protected override async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        await _catalog.LoadAsync(cancellationToken);
        await (_lastRunLook ?? Task.CompletedTask);
    }

    /// <inheritdoc/>
    protected override void OnShown()
    {
        _services.Jit.Changed += OnJitChanged;
        ShowSubtitle();
        _catalog.Attach(_listener);
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        _services.Jit.Changed -= OnJitChanged;
        _catalog.Detach(_listener);
    }

    // The stores give each of the two only once, so the shelf looks once, and not before it has a row that the line
    // can stand above. What an empty shelf did not tell is still there at a later start.
    private async Task LookForLastRunAsync(GameServices games)
    {
        void tell(string text) => LastRun = new LastRunViewModel(text, games, () => LastRun = null);
        try
        {
            await LastRunViewModel.LookAsync(
                games.Records,
                _services.Diagnostics.CrashRecords,
                () => tell(LastRunTexts.Crashed),
                session => tell(LastRunViewModel.TextOf(session)),
                CancellationToken.None);
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(ShelfViewModel), $"Looking for the last run failed with {exception.GetType().Name}.");
        }
    }

    private void OnJitChanged(object? sender, EventArgs e) => ShowSubtitle();

    partial void OnGroupsChanged(IReadOnlyList<ShelfGroup> value)
    {
        ShowSubtitle();
        if (value.Count > 0 && _services.Games is { } games)
        {
            _lastRunLook ??= LookForLastRunAsync(games);
        }
    }

    private void ShowSubtitle() => Subtitle = Groups.Count == 0 ? string.Empty : _services.Jit.Status?.State switch
    {
        null => string.Empty,
        JitState.Ready => ShelfTexts.ReadyToPlay,
        JitState.Failed => ShelfTexts.ReopenToPlay,
        _ => ShelfTexts.FirstStartPrepares,
    };

    private void OnCatalog(bool arranged)
    {
        Refusal = _catalog.Refusal;
        if (!_catalog.IsLoaded)
        {
            return;
        }

        if (arranged)
        {
            View = _catalog.Preferences.View;
            Arrange();
            if (_menuFor != _catalog.Preferences)
            {
                ShowMenu();
            }
        }

        ShowTrouble();
        ShowEmpty();
    }

    private void Arrange()
    {
        var preferences = _catalog.Preferences;
        List<ShelfRowViewModel> onDevice = [];
        List<ShelfRowViewModel> others = [];
        ShelfRowViewModel? builtIn = null;
        var any = false;
        foreach (var row in _catalog.Rows)
        {
            if (row.IsBuiltIn)
            {
                builtIn = row;
                continue;
            }

            if (row.IsOther && !preferences.ShowsTools)
            {
                continue;
            }

            any = true;
            var chosen = preferences.Source switch
            {
                ShelfSource.Steam => row.Id.Source == TitleSource.Steam,
                ShelfSource.Files => row.Id.Source == TitleSource.Local,
                _ => true,
            };
            if (chosen)
            {
                (row.OnDevice ? onDevice : others).Add(row);
            }
        }

        _isEmpty = onDevice.Count == 0 && others.Count == 0;
        _sourceHidesAll = any && _isEmpty;

        // What was used last comes first, and what was never used follows by name.
        onDevice.Sort(static (left, right) =>
            Nullable.Compare(right.LastUsed, left.LastUsed) is var byUse and not 0 ? byUse : ByName(left, right));

        // The downloads come first, in the order in which they run.
        others.Sort(static (left, right) =>
            left.Place.CompareTo(right.Place) is var byPlace and not 0 ? byPlace : ByName(left, right));

        // Last, also after it was used, so that it never stands before a game.
        if (builtIn is not null && preferences.Source == ShelfSource.All)
        {
            onDevice.Add(builtIn);
        }

        var groups = new List<ShelfGroup>(2);
        if (onDevice.Count > 0)
        {
            groups.Add(new(ShelfTexts.GroupOnDevice, onDevice));
        }

        if (others.Count > 0)
        {
            groups.Add(new(ShelfTexts.GroupNotDownloaded, others));
        }

        if (groups.Count != Groups.Count
            || groups.Where((group, index) => group.Title != Groups[index].Title || !group.Rows.SequenceEqual(Groups[index].Rows)).Any())
        {
            Groups = groups;
        }
    }

    internal static int ByName(ShelfRowViewModel left, ShelfRowViewModel right) =>
        string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase) is var byName and not 0
            ? byName
            : string.CompareOrdinal(left.IdText, right.IdText);

    private void ShowTrouble()
    {
        var text = string.Empty;
        if (_services.SteamLibrary is { } steam)
        {
            if (_services.Steam.Status.State == SteamSessionState.Offline)
            {
                text = LibraryTexts.CannotReachSteam;
            }
            else if (_services.Steam.SignInState == SteamSignInState.SignedIn)
            {
                var library = steam.Library.State;
                text = library.SyncProblem is { Length: > 0 } problem
                    ? UiLanguage.Sentences(problem, LibraryTexts.ListMayBeOld)
                    : library.SyncGap ?? string.Empty;
            }
        }

        // An empty shelf says it on its own page.
        TroubleText = _isEmpty
            ? string.Empty
            : UiLanguage.Sentences(text, _catalog.MissesPrograms ? ShelfTexts.ProgramsNotListed : string.Empty);
    }

    private void ShowEmpty()
    {
        if (!_isEmpty)
        {
            Empty = null;
            return;
        }

        var state = EmptyNow();
        if (_catalog.MissesPrograms)
        {
            state = state with { Detail = ShelfTexts.ProgramsNotListed };
        }

        if (Empty is null || state.Title != Empty.Title || state.Detail != Empty.Detail
            || !state.Buttons.Select(button => button.Text).SequenceEqual(Empty.Buttons.Select(button => button.Text)))
        {
            Empty = state;
        }
    }

    private ShelfEmptyState EmptyNow()
    {
        if (!_sourceHidesAll)
        {
            return NothingHere();
        }

        ShelfMenuItem everything = new(ShelfTexts.ShowEverything, ShowEverythingCommand);
        if (_catalog.Preferences.Source != ShelfSource.Steam || _services.SteamLibrary is null)
        {
            return new(ShelfTexts.NothingFromSource, string.Empty, [everything]);
        }

        // With Steam alone chosen, the reason is the one that a shelf without any title would give.
        return _catalog.NeedsSignIn
            ? new(ShelfTexts.NothingFromSource, string.Empty, [new(LibraryTexts.SignInToSteam, SignInCommand), everything])
            : NothingHere() with { Title = ShelfTexts.NothingFromSource, Buttons = [everything] };
    }

    private ShelfEmptyState NothingHere()
    {
        List<ShelfMenuItem> add = _services.Games is null ? [] : [new(ShelfTexts.AddFromFile, AddFromFileCommand)];
        if (_services.SteamLibrary is not { } steam)
        {
            return new(ShelfTexts.NothingHere, string.Empty, add);
        }

        var status = _services.Steam.Status;
        if (_services.Steam.SignInState != SteamSignInState.SignedIn)
        {
            return _catalog.NeedsSignIn
                ? new(ShelfTexts.NothingHere, ShelfTexts.NothingHereSignIn, [new(LibraryTexts.SignInToSteam, SignInCommand), .. add])
                : new(
                    ShelfTexts.NothingHere,
                    status.State == SteamSessionState.Offline ? LibraryTexts.CannotReachSteam
                        : status.IsAtRest ? DownloadTexts.NotConnected
                        : LibraryTexts.ConnectingToSteam,
                    add);
        }

        var library = steam.Library.State;
        var detail = library switch
        {
            { IsSyncing: true } => LibraryTexts.ReadingFromSteam,
            { SyncProblem: { Length: > 0 } problem } => UiLanguage.Sentences(problem, LibraryTexts.ListMayBeOld),
            _ when status.State == SteamSessionState.Offline => LibraryTexts.CannotReachSteam,
            { SyncedAt: null } => LibraryTexts.ReadingFromSteam,
            { SyncGap: { Length: > 0 } gap } => gap,
            _ => LibraryTexts.NoGamesListed,
        };
        return new(ShelfTexts.NothingHere, detail, add);
    }

    private void ShowMenu()
    {
        var now = _catalog.Preferences;
        _menuFor = now;
        ShelfMenuItem view(string text, ShelfView view) =>
            new(text, new RelayCommand(() => _catalog.Choose(_catalog.Preferences with { View = view })), now.View == view);
        ShelfMenuItem source(string text, ShelfSource source) =>
            new(text, new RelayCommand(() => _catalog.Choose(_catalog.Preferences with { Source = source })), now.Source == source);
        Menu =
        [
            [view(ShelfTexts.ViewList, ShelfView.List), view(ShelfTexts.ViewCovers, ShelfView.Covers)],
            [
                source(ShelfTexts.AllSources, ShelfSource.All),
                source(ShelfTexts.SteamOnly, ShelfSource.Steam),
                source(ShelfTexts.FilesOnly, ShelfSource.Files),
            ],
            [
                new(
                    ShelfTexts.ShowTools,
                    new RelayCommand(() => _catalog.Choose(_catalog.Preferences with { ShowsTools = !_catalog.Preferences.ShowsTools })),
                    now.ShowsTools),
            ],
        ];
    }

    // The search lists what the account owns, so a player who is not signed in signs in first.
    [RelayCommand]
    private Task GetFromSteamAsync(CancellationToken cancellationToken)
    {
        if (_catalog.NeedsSignIn)
        {
            return SignInAsync(cancellationToken);
        }

        _showSearch();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private Task AddFromFileAsync(CancellationToken cancellationToken)
    {
        if (Adding is not null || _services.Games is not { } games)
        {
            return Task.CompletedTask;
        }

        var unzip = _services.Files is { } files
            ? new UnzipServices(files, _services.UserDefaults, _dispatcher)
            : null;
        var adding = new ImportViewModel(games, _catalog.Navigator(), Log, unzip: unzip);
        adding.PropertyChanged += OnAddingChanged;
        adding.NotifyShown();
        var load = adding.LoadAsync(cancellationToken);
        Adding = adding;
        return load;
    }

    [RelayCommand]
    private void CloseAdding()
    {
        // Nothing else would show that a copy or an unpacking goes on.
        if (Adding is not { IsAtWork: false } adding)
        {
            return;
        }

        adding.PropertyChanged -= OnAddingChanged;
        adding.PickCommand.Cancel();
        adding.ChooseCommand.Cancel();
        adding.NotifyHidden();
        Adding = null;
    }

    private void OnAddingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ImportViewModel.IsBusy)
            && sender is ImportViewModel { IsBusy: false, Imported: { } id } adding)
        {
            CloseAdding();
            _ = OpenAddedAsync(id, adding.Name.Trim());
        }
    }

    private async Task OpenAddedAsync(TitleId id, string name)
    {
        await _catalog.LoadAsync(CancellationToken.None);
        var title = _catalog.Rows.FirstOrDefault(row => row.Id == id)?.Local
            ?? new Title(id, name, InstallState.Installed, LaunchPath.Unclassified);
        await _catalog.OpenAsync(title, CancellationToken.None);
    }

    // Pulling the page down.
    [RelayCommand]
    private Task RefreshAsync() => _catalog.PullAsync();

    [RelayCommand]
    private Task SignInAsync(CancellationToken cancellationToken)
    {
        var navigator = _catalog.Navigator();
        return navigator.PushAsync(new SignInViewModel(_services.Steam, _dispatcher, navigator, Log), cancellationToken);
    }

    [RelayCommand]
    private void ShowEverything() => _catalog.Choose(_catalog.Preferences with { Source = ShelfSource.All });

    [RelayCommand]
    private void DismissRefusal() => _catalog.DismissRefusal();
}
