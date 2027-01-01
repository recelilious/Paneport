// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Covers;
using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Steam;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The native Downloads page: the downloads in groups by what they do, and the updates that are known. The
/// page holds no rule; it shows these members.
/// </summary>
public sealed partial class DownloadsPageViewModel : PageViewModel, IRefusalSource, IQuestionSource
{
    private readonly ShelfCatalog _catalog;
    private readonly AppServices _services;
    private readonly SteamLibraryServices _steam;
    private readonly IUiDispatcher _dispatcher;
    private readonly Action _findGames;
    private readonly Action<bool> _listener;
    private readonly Dictionary<uint, DownloadItemViewModel> _items = [];
    private uint? _asked;

    internal DownloadsPageViewModel(
        ShelfCatalog catalog,
        AppServices services,
        SteamLibraryServices steam,
        IUiDispatcher dispatcher,
        Action findGames)
        : base(services.Log)
    {
        _catalog = catalog;
        _services = services;
        _steam = steam;
        _dispatcher = dispatcher;
        _findGames = findGames;
        _listener = _ => Show();
    }

    /// <inheritdoc/>
    public override string Header => DownloadTexts.Header;

    /// <summary>Gets the groups that hold rows. It is replaced only when rows or group texts change.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<DownloadGroup> Groups { get; private set; } = [];

    /// <summary>Gets what stands on an empty page; null while there are rows, and until the page has loaded.</summary>
    [ObservableProperty]
    public partial ShelfEmptyState? Empty { get; private set; }

    /// <inheritdoc/>
    [ObservableProperty]
    public partial TitleQuestion? Question { get; private set; }

    /// <inheritdoc/>
    [ObservableProperty]
    public partial string Refusal { get; private set; } = string.Empty;

    /// <inheritdoc/>
    public string RefusalTitle => _catalog.RefusalTitle;

    /// <inheritdoc/>
    public string RefusalButton { get; } = ShelfTexts.Ok;

    /// <inheritdoc/>
    protected override Task OnLoadAsync(CancellationToken cancellationToken) => _catalog.LoadAsync(cancellationToken);

    /// <inheritdoc/>
    protected override void OnShown() => _catalog.Attach(_listener);

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        _catalog.Detach(_listener);
        DropQuestion();
    }

    internal Task OpenAsync(DownloadItemViewModel item, CancellationToken cancellationToken) =>
        _catalog.OpenAsync(item.AppId, item.Name, cancellationToken);

    internal Task RunAsync(DownloadItemViewModel item) => item.Action switch
    {
        ShelfAction.Pause => PauseAsync(item.AppId),
        ShelfAction.Resume or ShelfAction.Retry or ShelfAction.SignIn => _catalog.RequestAsync(
            item.AppId,
            item.Download?.IsUpdate == true ? ShelfTexts.NotUpdatedTitle : ShelfTexts.NotDownloadedTitle,
            static (library, appId) => library.ResumeAsync(appId, CancellationToken.None)),
        ShelfAction.Update => _catalog.RequestAsync(
            item.AppId,
            ShelfTexts.NotUpdatedTitle,
            static (library, appId) => library.InstallAsync(appId, CancellationToken.None)),
        _ => Task.CompletedTask,
    };

    internal Task PauseAsync(uint appId) => ChangeAsync(appId, static (library, appId) => library.PauseAsync(appId));

    internal Task MoveToFrontAsync(uint appId) =>
        ChangeAsync(appId, static (library, appId) => library.MoveToFrontAsync(appId));

    // It asks first when something would be deleted.
    internal Task CancelAsync(DownloadItemViewModel item)
    {
        if (item.Download is not { } download || !DownloadRules.CanCancel(download))
        {
            return Task.CompletedTask;
        }

        if (download.WrittenBytes <= 0)
        {
            return CancelNowAsync(download.AppId);
        }

        var appId = download.AppId;
        _asked = appId;
        Question = SteamTitleSide.CancelQuestion(
            download.IsUpdate ? DownloadTexts.CancelUpdateOf(item.Name) : DownloadTexts.CancelDownloadOf(item.Name),
            download,
            new AsyncRelayCommand(() => ConfirmCancelAsync(appId)),
            new RelayCommand(DropQuestion));
        return Task.CompletedTask;
    }

    // An answer to a question that the page took away does nothing.
    private Task ConfirmCancelAsync(uint appId)
    {
        if (_asked != appId)
        {
            return Task.CompletedTask;
        }

        DropQuestion();
        return CancelNowAsync(appId);
    }

    private Task CancelNowAsync(uint appId) =>
        ChangeAsync(appId, static (library, appId) => library.CancelAsync(appId));

    private Task ChangeAsync(uint appId, Func<ISteamLibrary, uint, Task> change) => _catalog.RequestAsync(
        appId,
        DownloadTexts.NotChangedTitle,
        async (library, id) =>
        {
            await change(library, id);
            return InstallAnswer.Accepted;
        });

    internal TitleCover? CoverOf(uint appId) => _catalog.CoverOf(appId);

    private void DropQuestion()
    {
        _asked = null;
        Question = null;
    }

    private void Show()
    {
        Refusal = _catalog.Refusal;
        var state = _steam.Library.State;

        List<DownloadItemViewModel> running = [];
        List<DownloadItemViewModel> next = [];
        List<DownloadItemViewModel> stopped = [];
        foreach (var download in state.Downloads)
        {
            var item = ItemOf(download.AppId);
            item.Show(download, download.Status == InstallStatus.Queued ? next.Count : -1);
            var group = download.Status switch
            {
                InstallStatus.Downloading => running,
                InstallStatus.Queued => next,
                _ => stopped,
            };
            group.Add(item);
        }

        var downloading = state.Downloads.Select(download => download.AppId).ToHashSet();
        var updates = _catalog.Rows
            .Where(row => row.OffersUpdate
                && row.Id.SteamAppId is { } appId && !downloading.Contains(appId))
            .ToList();
        updates.Sort(ShelfViewModel.ByName);
        List<DownloadItemViewModel> known = [];
        foreach (var row in updates)
        {
            var item = ItemOf(row.Id.SteamAppId!.Value);
            item.Show(row);
            known.Add(item);
        }

        // Neither sentence is true of a download that goes on only once the player has done something.
        var needsThePlayer = running.Any(
            static item => item.Download is { WaitsFor: DownloadWait.SignIn or DownloadWait.NewTry });
        var footer = state.RunsInBackground switch
        {
            _ when needsThePlayer => string.Empty,
            true => DownloadTexts.RunsWithoutTheApp,
            false => DownloadTexts.NoBackground,
            null => string.Empty,
        };
        var waitsForWifi = next.Any(static item => item.Download is { WaitsFor: DownloadWait.Wifi });
        List<DownloadGroup> groups =
        [
            new(DownloadGroupKind.Running, string.Empty, running, footer),
            new(
                DownloadGroupKind.Next,
                DownloadTexts.GroupNext,
                next,
                waitsForWifi ? DownloadTexts.WaitsBecauseOfTheSwitch : string.Empty),
            new(DownloadGroupKind.Stopped, DownloadTexts.GroupStopped, stopped),
            new(DownloadGroupKind.Updates, DownloadTexts.GroupUpdates, known),
        ];
        groups.RemoveAll(group => group.Rows.Count == 0);
        Forget(groups);
        if (groups.Count != Groups.Count || groups.Where((group, index) => !IsSame(group, Groups[index])).Any())
        {
            Groups = groups;
        }

        if (_asked is { } asked
            && !state.Downloads.Any(download => download.AppId == asked && DownloadRules.CanCancel(download)))
        {
            DropQuestion();
        }

        ShowEmpty();
    }

    private static bool IsSame(DownloadGroup left, DownloadGroup right) =>
        left.Kind == right.Kind && left.Title == right.Title && left.Footer == right.Footer
            && left.Rows.SequenceEqual(right.Rows);

    private DownloadItemViewModel ItemOf(uint appId)
    {
        if (!_items.TryGetValue(appId, out var item))
        {
            _items[appId] = item = new DownloadItemViewModel(this, appId);
        }

        return item;
    }

    private void Forget(List<DownloadGroup> groups)
    {
        var listed = groups.SelectMany(group => group.Rows).Select(item => item.AppId).ToHashSet();
        foreach (var appId in _items.Keys.Where(appId => !listed.Contains(appId)).ToList())
        {
            _items.Remove(appId);
        }
    }

    private void ShowEmpty()
    {
        if (Groups.Count > 0 || !_catalog.IsLoaded)
        {
            Empty = null;
            return;
        }

        var needsSignIn = _catalog.NeedsSignIn;
        var detail = needsSignIn ? DownloadTexts.SignInToDownload : DownloadTexts.HowToDownload;
        var button = needsSignIn
            ? new ShelfMenuItem(LibraryTexts.SignInToSteam, SignInCommand)
            : new ShelfMenuItem(DownloadTexts.FindGames, FindGamesCommand);
        var title = DownloadTexts.NothingDownloads;
        if (Empty is null || Empty.Title != title || Empty.Detail != detail || Empty.Buttons[0].Text != button.Text)
        {
            Empty = new(title, detail, [button]);
        }
    }

    // Pulling the list down.
    [RelayCommand]
    private Task RefreshAsync() => _catalog.PullAsync();

    [RelayCommand]
    private void FindGames() => _findGames();

    [RelayCommand]
    private Task SignInAsync(CancellationToken cancellationToken)
    {
        var navigator = _catalog.Navigator();
        return navigator.PushAsync(
            new SignInViewModel(_services.Steam, _dispatcher, navigator, Log), cancellationToken);
    }

    [RelayCommand]
    private void DismissRefusal() => _catalog.DismissRefusal();
}
