// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Covers;
using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Steam;

namespace Paneport.Core.ViewModels.Shelf;

// The rows that the shelf and the search share. It follows the library, the times of use and the clock
// while at least one of the two pages is shown, and does what a row asks. Everything runs on the UI thread.
internal sealed class ShelfCatalog
{
    private static readonly TimeSpan s_clockPeriod = TimeSpan.FromMinutes(1);

    private readonly AppServices _services;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly Action _showDownloads;
    private readonly DeveloperMode _developer;
    private readonly SteamFollower _follower;
    private readonly DownloadRequests _requests;
    // Steam rows go by app ID, so that reading the library makes no identity for a title that it knows.
    private readonly Dictionary<TitleId, ShelfRowViewModel> _localRows = [];
    private readonly Dictionary<uint, ShelfRowViewModel> _steamRows = [];
    private IReadOnlyList<Title> _local = [];
    private Action<bool>? _listeners;
    private ITimer? _clock;
    private long _pass;
    private long _loads;

    public ShelfCatalog(
        AppServices services,
        IUiDispatcher dispatcher,
        TimeProvider time,
        Func<INavigator> navigator,
        Action showDownloads,
        DeveloperMode developer)
    {
        _developer = developer;
        _services = services;
        _dispatcher = dispatcher;
        _time = time;
        Navigator = navigator;
        _showDownloads = showDownloads;
        _follower = new SteamFollower(dispatcher, () => Refresh(arranged: false));
        _requests = new DownloadRequests(
            services,
            dispatcher,
            navigator,
            (appId, answer) => Refuse(
                _steamRows.GetValueOrDefault(appId)?.OnDevice == true ? ShelfTexts.NotUpdatedTitle : ShelfTexts.NotDownloadedTitle,
                SteamTitleTexts.Refusal(answer)));
        _requests.Changed += (_, _) => Refresh(arranged: false);
    }

    // Raised once, after the titles were read for the first time.
    public event EventHandler? FirstLoaded;

    // Whether a title is on the phone or was added, as the sources say now, also while no page is attached. The check
    // program is there from the start, so it is none.
    public bool HasTitles =>
        _local.Any(title => !title.IsBuiltIn) || _services.SteamLibrary?.Library.State.Titles.Any(ShelfRowViewModel.IsOnDevice) == true;

    // Opens the page of the check program, or null where the library does not have it.
    public ICommand? OpenGameCheck => _local.FirstOrDefault(title => title.IsBuiltIn) is { } check
        ? new AsyncRelayCommand(token => OpenAsync(check, token))
        : null;

    // The stack of the tab that the user is on, which pages are pushed to.
    public Func<INavigator> Navigator { get; }

    public IEnumerable<ShelfRowViewModel> Rows => _localRows.Values.Concat(_steamRows.Values);

    public bool IsLoaded { get; private set; }

    // No sign-in is kept, or only one that a sign-out could not delete, so nothing connects by itself. A player whose
    // connection is on its way or lost still has the list that was kept.
    public bool NeedsSignIn =>
        _services.Steam.SignInState != SteamSignInState.SignedIn
        && _services.Steam.Status is { State: not SteamSessionState.Offline } status
        && (status.SignInSaved != true || status.State == SteamSessionState.SigningOut || status.SignOutFailed);

    // Whether the added programs could not be read the last time. The rows keep what an earlier reading listed.
    public bool MissesPrograms { get; private set; }

    public ShelfPreferences Preferences { get; private set; } = ShelfPreferences.Of(AppSettings.Default);

    // Why the latest request was refused, or an empty text, and the heading for it.
    public string Refusal { get; private set; } = string.Empty;

    public string RefusalTitle { get; private set; } = string.Empty;

    // Changes when every row has to take its cover anew (CoverStore.Round).
    internal int CoverRound => _services.SteamLibrary?.Covers?.Round ?? 0;

    internal TitleCover? CoverOf(SteamTitle title) => _services.SteamLibrary?.Covers?.Of(title.AppId, title.Cover);

    // Whether the title has to wait for Steam before what the player tapped can go on.
    internal bool WaitsForSteam(uint appId) => _requests.IsWaiting(appId);

    // The one that the title's row has.
    internal TitleCover? CoverOf(uint appId) => _steamRows.GetValueOrDefault(appId)?.Cover;

    // The listener hears of every change; its argument says whether the order or the filters have to be applied again.
    public void Attach(Action<bool> listener)
    {
        var first = _listeners is null;
        _listeners += listener;
        if (first)
        {
            _follower.Activate();
            if (_services.SteamLibrary is { } steam)
            {
                steam.Library.Changed += _follower.Handler;
                _services.Steam.StatusChanged += _follower.Handler;
            }

            if (_services.LastUsed is { } lastUsed)
            {
                lastUsed.Changed += _follower.Handler;
            }

            var follower = _follower;
            _clock = _time.CreateTimer(_ => follower.Handler(this, EventArgs.Empty), null, s_clockPeriod, s_clockPeriod);
        }

        Refresh(arranged: true);

        // A program may have been added or removed while neither page was shown.
        if (first && IsLoaded)
        {
            _ = LoadAsync(CancellationToken.None);
        }
    }

    public void Detach(Action<bool> listener)
    {
        _listeners -= listener;
        if (_listeners is not null)
        {
            return;
        }

        _follower.Deactivate();
        if (_services.SteamLibrary is { } steam)
        {
            steam.Library.Changed -= _follower.Handler;
            _services.Steam.StatusChanged -= _follower.Handler;
        }

        if (_services.LastUsed is { } lastUsed)
        {
            lastUsed.Changed -= _follower.Handler;
        }

        _clock?.Dispose();
        _clock = null;
    }

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        var load = ++_loads;
        var settings = IsLoaded ? null : await _services.Settings.LoadAsync(cancellationToken);
        if (_services.LastUsed is { } lastUsed)
        {
            await lastUsed.LoadAsync(cancellationToken);
        }

        IReadOnlyList<Title>? titles = null;
        try
        {
            titles = await _services.Library.GetTitlesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The games of Steam show without the added programs, and the shelf says what is missing.
            _services.Log.Write(LogLevel.Warning, nameof(ShelfCatalog), $"Listing the added programs failed with {exception.GetType().Name}.");
        }

        // A later reading has the newer answer.
        if (load != _loads)
        {
            return;
        }

        if (settings is not null && !IsLoaded)
        {
            Preferences = ShelfPreferences.Of(settings);
        }

        MissesPrograms = titles is null;
        if (titles is not null)
        {
            // The Steam titles come from the Steam library, which is newer than any list.
            _local = [.. titles.Where(title => title.Id.Source == TitleSource.Local)];
        }

        var first = !IsLoaded;
        IsLoaded = true;
        Refresh(arranged: true);
        if (first)
        {
            FirstLoaded?.Invoke(this, EventArgs.Empty);
        }
    }

    // A choice before the settings were read would be overwritten by them, or would overwrite them.
    public void Choose(ShelfPreferences preferences)
    {
        if (!IsLoaded || preferences == Preferences)
        {
            return;
        }

        Preferences = preferences;
        Refresh(arranged: true);
        _ = SaveAsync();
    }

    public void DismissRefusal() => Refuse(string.Empty, string.Empty);

    public DateOnly DayOf(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, _time.LocalTimeZone).DateTime);

    public Task OpenAsync(ShelfRowViewModel row, CancellationToken cancellationToken) =>
        OpenAsync(row, starts: false, cancellationToken);

    // The page of a title, which starts it by itself for a player who tapped Start on the shelf.
    private Task OpenAsync(ShelfRowViewModel row, bool starts, CancellationToken cancellationToken)
    {
        if (row.Local is { } local)
        {
            return OpenAsync(local, starts, row.WasPlayed, cancellationToken);
        }

        return row.Id.SteamAppId is { } appId
            ? OpenAsync(appId, row.Name, starts, cancellationToken)
            : Task.CompletedTask;
    }

    // The page of a Steam title.
    public Task OpenAsync(uint appId, string name, CancellationToken cancellationToken) =>
        OpenAsync(appId, name, starts: false, cancellationToken);

    // The same under the name that the library has for it. The rows follow the library only while a page is attached.
    public Task OpenAsync(uint appId, CancellationToken cancellationToken)
    {
        var name = _services.SteamLibrary?.Library.State.Titles.FirstOrDefault(title => title.AppId == appId)?.Name;
        return OpenAsync(
            appId, string.IsNullOrWhiteSpace(name) ? LibraryTexts.SteamApp(appId) : name, cancellationToken);
    }

    private Task OpenAsync(uint appId, string name, bool starts, CancellationToken cancellationToken)
    {
        if (_services.SteamLibrary is not { } steam)
        {
            return Task.CompletedTask;
        }

        var navigator = Navigator();
        var log = _services.Log;
        var model = new SteamTitleDetailsViewModel(appId, name, steam, log, navigator, session: _services.Steam)
        {
            Requests = _requests,
            Saves = _services.Saves,
        };
        var side = new SteamTitleSide(
            model,
            steam,
            _showDownloads,
            token => navigator.PushAsync(new SignInViewModel(_services.Steam, _dispatcher, navigator, log), token),
            ReadSteamAsync);
        return PushPageAsync(
            TitleId.Steam(appId), name, side, steam.Compat, steam.Games, navigator, starts ? IsInFront : null,
            cancellationToken);
    }

    // The page of an added program, which the sheet that adds one opens as well.
    public Task OpenAsync(Title title, CancellationToken cancellationToken) =>
        OpenAsync(title, starts: false, wasPlayed: false, cancellationToken);

    // The first start of a protected program waits for a tap on its page, where the player can read what to expect.
    private Task OpenAsync(Title title, bool starts, bool wasPlayed, CancellationToken cancellationToken)
    {
        var navigator = Navigator();
        var games = _services.Games;
        var model = new TitleDetailsViewModel(new TitleViewModel(title), _services.Log, games, navigator)
        {
            Saves = _services.Saves,
        };

        // A removal can end after the player went back, when the shelf has read the programs already.
        model.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(TitleDetailsViewModel.IsRemoved) && _listeners is not null)
            {
                _ = LoadAsync(CancellationToken.None);
            }
        };
        var side = new AddedTitleSide(model);
        return PushPageAsync(
            title.Id, title.Name, side, games?.Compat, games, navigator,
            starts ? () => IsInFront() && (wasPlayed || !side.Warns) : null,
            cancellationToken);
    }

    private Task PushPageAsync(
        TitleId id,
        string name,
        TitleSide side,
        CompatDatabase? compat,
        GameServices? games,
        INavigator navigator,
        Func<bool>? mayStart,
        CancellationToken cancellationToken)
    {
        var settings = compat is null
            ? null
            : new TitleSettingsViewModel(
                id, name, compat, games?.Controller.ScreenRefreshRate ?? 0, _services.PrefixNotes, navigator,
                _services.Log, _services.PresetPages, games?.Importer.IsGameCheck(id) == true);
        return navigator.PushAsync(
            new TitlePageViewModel(
                id, name, side, settings, _developer, navigator, _services.Log, mayStart),
            cancellationToken);
    }

    // A game that starts while the player is elsewhere would take the screen, or fail, unseen.
    private bool IsInFront() => _services.Presence is not { Current: not AppPresence.Active };

    public async Task RunAsync(ShelfRowViewModel row, CancellationToken cancellationToken)
    {
        switch (row.Action)
        {
            case ShelfAction.Start:
                // The title's page starts it, so that a question, a refusal and what goes on have their place.
                await OpenAsync(row, starts: true, cancellationToken);
                break;
            case ShelfAction.ShowDownload:
                _showDownloads();
                break;
            case ShelfAction.Update or ShelfAction.Download:
                await RequestAsync(row, static (library, appId) => library.InstallAsync(appId, CancellationToken.None));
                break;
            case ShelfAction.Resume or ShelfAction.Retry or ShelfAction.SignIn:
                await RequestAsync(row, static (library, appId) => library.ResumeAsync(appId, CancellationToken.None));
                break;
        }
    }

    // Reads the library again, or connects again, and lists the added programs afresh.
    public Task PullAsync()
    {
        _services.SteamLibrary?.Covers?.TryAgain();
        return Task.WhenAll(ReadSteamAsync(), LoadAsync(CancellationToken.None));
    }

    // It never fails. The states of the session and of the library say what came of it.
    private async Task ReadSteamAsync()
    {
        if (_services.SteamLibrary is not { } steam)
        {
            return;
        }

        try
        {
            if (_services.Steam.Status.IsAtRest)
            {
                _ = await _services.Steam.ResumeAsync(CancellationToken.None);
            }
            else if (_services.Steam.SignInState == SteamSignInState.SignedIn)
            {
                await steam.Library.SyncAsync(CancellationToken.None);
            }
        }
        catch (Exception exception)
        {
            // The library and the service report a failure in their state; anything else is logged by type.
            _services.Log.Write(LogLevel.Warning, nameof(ShelfCatalog), $"Refreshing failed with {exception.GetType().Name}.");
        }
    }

    private Task RequestAsync(ShelfRowViewModel row, Func<ISteamLibrary, uint, Task<InstallAnswer>> request) =>
        row.Id.SteamAppId is { } appId
            ? RequestAsync(
                appId,
                row.Action == ShelfAction.Update ? ShelfTexts.NotUpdatedTitle : ShelfTexts.NotDownloadedTitle,
                request)
            : Task.CompletedTask;

    // Asks the library for something. The alert shows under the heading what it refused or could not do.
    public Task RequestAsync(uint appId, string refusalTitle, Func<ISteamLibrary, uint, Task<InstallAnswer>> request) =>
        _services.SteamLibrary is { } steam
            ? _requests.AskAsync(
                appId,
                () => request(steam.Library, appId),
                answer => Refuse(refusalTitle, SteamTitleTexts.Refusal(answer)))
            : Task.CompletedTask;

    private async Task SaveAsync()
    {
        try
        {
            await _services.Settings.UpdateAsync(
                saved =>
                {
                    // Read when the save runs, so that saves in any order leave the latest choice.
                    var now = Preferences;
                    return saved with { ShelfView = now.View, ShelfSource = now.Source, ShelfShowsTools = now.ShowsTools };
                },
                CancellationToken.None);
        }
        catch (Exception exception)
        {
            _services.Log.Write(LogLevel.Warning, nameof(ShelfCatalog), $"Saving the shelf's choices failed with {exception.GetType().Name}.");
        }
    }

    private void Refuse(string title, string sentence)
    {
        RefusalTitle = title;
        Refusal = sentence;
        _listeners?.Invoke(false);
    }

    private void Refresh(bool arranged)
    {
        if (IsLoaded)
        {
            arranged |= ReadRows();
        }

        _listeners?.Invoke(arranged);
    }

    // Brings the rows in line with the titles. A title whose facts did not change costs a lookup only.
    private bool ReadRows()
    {
        var pass = ++_pass;
        var moved = false;
        var today = DayOf(_time.GetUtcNow());
        var uses = _services.LastUsed?.Snapshot ?? ReadOnlyDictionary<TitleId, LastUse>.Empty;
        var listed = 0;
        foreach (var title in _local)
        {
            if (!_localRows.TryGetValue(title.Id, out var row))
            {
                _localRows[title.Id] = row = new ShelfRowViewModel(this, title.Id);
            }

            listed += row.Mark(pass);
            moved |= row.Show(title, uses.GetValueOrDefault(row.Id), today);
        }

        moved |= Prune(_localRows, pass, listed);
        if (_services.SteamLibrary is not { } steam)
        {
            return moved;
        }

        var state = steam.Library.State;
        var downloads = new Dictionary<uint, (SteamDownload Download, int Place)>(state.Downloads.Count);
        for (var place = 0; place < state.Downloads.Count; place++)
        {
            downloads[state.Downloads[place].AppId] = (state.Downloads[place], place);
        }

        listed = 0;
        foreach (var title in state.Titles)
        {
            if (!_steamRows.TryGetValue(title.AppId, out var row))
            {
                _steamRows[title.AppId] = row = new ShelfRowViewModel(this, title.Id);
            }

            listed += row.Mark(pass);
            var found = downloads.TryGetValue(title.AppId, out var entry);
            moved |= row.Show(
                title, found ? entry.Download : null, found ? entry.Place : int.MaxValue, uses.GetValueOrDefault(row.Id), today);
        }

        return Prune(_steamRows, pass, listed) || moved;
    }

    // Takes away the rows of titles that the latest reading did not list; true when there were any.
    private static bool Prune<TKey>(Dictionary<TKey, ShelfRowViewModel> rows, long pass, int listed)
        where TKey : notnull
    {
        if (listed == rows.Count)
        {
            return false;
        }

        foreach (var (key, _) in rows.Where(entry => entry.Value.Pass != pass).ToList())
        {
            rows.Remove(key);
        }

        return true;
    }
}
