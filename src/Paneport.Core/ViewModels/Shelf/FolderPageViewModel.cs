// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Files;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// A folder of the file manager (<c>docs/design/native-pages.md</c> section 24). What may be done with an entry
/// comes from <see cref="FileItem.Allowed"/> and from the plan of the work; the page holds no rule of its own.
/// </summary>
public sealed partial class FolderPageViewModel : PageViewModel, IQuestionSource, IRefusalSource
{
    private readonly FileDesk _desk;
    private readonly INavigator _navigator;
    private readonly FileLocation _folder;
    private readonly AsyncRelayCommand _put;
    private readonly Dictionary<string, FileEntryViewModel> _known = new(StringComparer.Ordinal);
    private bool _changeable;
    private bool _loaded;
    private bool _shown;
    private int _round;

    // The Steam title whose download has to end before anything can be changed here.
    private uint? _busyTitle;

    internal FolderPageViewModel(FileDesk desk, FileLocation folder, string name, INavigator navigator, ILog log)
        : base(log)
    {
        _desk = desk;
        _folder = folder;
        _navigator = navigator;
        _put = new AsyncRelayCommand(PutAsync);
        Header = name;
    }

    /// <inheritdoc/>
    public override string Header { get; }

    /// <summary>Gets the entries: folders first, then files, each by name.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<FileEntryViewModel> Entries { get; private set; } = [];

    /// <summary>Gets why nothing can be changed here now, which stands below the list, or an empty text.</summary>
    [ObservableProperty]
    public partial string Note { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the button below <see cref="Note"/>, which opens the page that the note sends the player to, or null.
    /// </summary>
    [ObservableProperty]
    public partial ShelfMenuItem? NoteButton { get; private set; }

    /// <summary>Gets what stands in the place of an empty list, or of a folder that is gone.</summary>
    [ObservableProperty]
    public partial string? EmptyText { get; private set; }

    /// <summary>Gets the menu behind the plus sign; empty where nothing can be changed.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ShelfMenuItem> AddItems { get; private set; } = [];

    /// <summary>Gets whether entries can be ticked now.</summary>
    [ObservableProperty]
    public partial bool IsSelecting { get; private set; }

    /// <summary>Gets the button that begins or ends ticking, or an empty text where there is nothing to tick.</summary>
    [ObservableProperty]
    public partial string SelectText { get; private set; } = string.Empty;

    /// <summary>
    /// Gets what can be done with the ticked entries. An entry whose command cannot run is not offered for them.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<ShelfMenuItem> SelectionActions { get; private set; } = [];

    /// <summary>Gets the bar at the bottom, or null.</summary>
    [ObservableProperty]
    public partial FileBar? Bar { get; private set; }

    /// <inheritdoc/>
    [ObservableProperty]
    public partial TitleQuestion? Question { get; private set; }

    /// <summary>Gets the name that is asked for, or null.</summary>
    [ObservableProperty]
    public partial NameQuestion? NameQuestion { get; private set; }

    /// <inheritdoc/>
    public string Refusal => _desk.Refusal;

    /// <inheritdoc/>
    public string RefusalTitle => FileTexts.NotDone;

    /// <inheritdoc/>
    public string RefusalButton => FileTexts.Ok;

    /// <inheritdoc/>
    public IRelayCommand DismissRefusalCommand => _desk.DismissRefusalCommand;

    // For tests, which report to the running work.
    internal FileDesk Desk => _desk;

    // The readings that returns and works started, which nothing else awaits; tests do. A newer one shows in place of
    // an older one and does not end it, so this ends with the last of them.
    internal Task Reading { get; private set; } = Task.CompletedTask;

    /// <inheritdoc/>
    protected override Task OnLoadAsync(CancellationToken cancellationToken) => ReadAsync(cancellationToken);

    /// <inheritdoc/>
    protected override void OnShown()
    {
        _shown = true;
        _desk.PropertyChanged += OnDeskChanged;
        _desk.Stale += OnStale;
        ShowBar();
        OnPropertyChanged(nameof(Refusal));
        if (_loaded)
        {
            ReadAgain();
        }
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        _shown = false;
        _desk.PropertyChanged -= OnDeskChanged;
        _desk.Stale -= OnStale;
        SetSelecting(false);

        // Nobody answers a question of a page that is gone, so it counts as cancelled.
        DropQuestions();
        _desk.GiveUpWaiting();
    }

    private async Task ReadAsync(CancellationToken cancellationToken)
    {
        var round = ++_round;
        FileListing listing;
        try
        {
            listing = await _desk.Manager.ListAsync(_folder, cancellationToken);
        }
        catch (IOException exception)
        {
            if (round == _round)
            {
                _loaded = true;
                _changeable = false;
                _known.Clear();
                Entries = [];
                ShowNote(null);
                AddItems = [];

                // The file manager's own sentence, which names no path.
                EmptyText = exception.Message;
                SetSelecting(false);
                ShowBar();
            }

            return;
        }

        if (round != _round)
        {
            return;
        }

        _loaded = true;
        _changeable = listing.Unchangeable is null;
        Show(listing);
        await _desk.PruneAsync();
    }

    private void Show(FileListing listing)
    {
        List<FileEntryViewModel> entries = [];
        foreach (var item in listing.Items
            .OrderByDescending(item => item.Kind == FileItemKind.Folder)
            .ThenBy(item => item.Name, FileNameOrder.Instance))
        {
            if (!_known.TryGetValue(item.Name, out var entry))
            {
                _known[item.Name] = entry = new FileEntryViewModel(item, OpenAsync);
            }

            entry.Show(item, MenuOf(entry, item));
            entries.Add(entry);
        }

        foreach (var name in _known.Keys.Except(entries.Select(entry => entry.Name)).ToList())
        {
            _known.Remove(name);
        }

        if (!entries.SequenceEqual(Entries))
        {
            Entries = entries;
        }

        ShowNote(listing.Unchangeable);
        EmptyText = entries.Count == 0 ? FileTexts.EmptyFolder : null;
        AddItems = !_changeable ? [] :
        [
            new(FileTexts.NewFolder, new AsyncRelayCommand(() => _desk.WorkAsync(FileWork.NewFolder, NewFolderAsync))),
            new(FileTexts.Import, new AsyncRelayCommand(() => _desk.WorkAsync(FileWork.Import, ImportAsync))),
        ];
        SetSelecting(IsSelecting && entries.Count > 0);
        ShowBar();
    }

    private void ShowNote(FileRefusal? refusal)
    {
        Note = refusal?.Text ?? string.Empty;
        _busyTitle = _desk.OpenTitle is null ? null : refusal?.AppId;
        NoteButton = _busyTitle is null ? null : new(FileTexts.OpenItsPage, OpenTitleCommand);
    }

    // The way back leads here, where the folder is read again.
    [RelayCommand]
    private Task OpenTitleAsync(CancellationToken cancellationToken) =>
        _busyTitle is { } appId && _desk.OpenTitle is { } open ? open(appId, cancellationToken) : Task.CompletedTask;

    private List<IReadOnlyList<ShelfMenuItem>> MenuOf(FileEntryViewModel entry, FileItem item)
    {
        List<IReadOnlyList<ShelfMenuItem>> sections = [];

        // Unpacking makes a folder beside the archive, so it needs a folder that can be changed.
        // Only zip is read, although other archives have the same symbol.
        if (item.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && item.Kind == FileItemKind.Archive
            && _changeable && item.Allowed != FileActions.None)
        {
            sections.Add(
                [entryOf(FileTexts.UnzipHere, () => _desk.WorkAsync(FileWork.Unzip, token => UnzipAsync(entry.Item, token)))]);
        }

        List<ShelfMenuItem> items = [];
        if (item.Allowed.HasFlag(FileActions.Copy))
        {
            items.Add(entryOf(FileTexts.Copy, () => Hold([entry.Item], moves: false)));
        }

        if (item.Allowed.HasFlag(FileActions.Move))
        {
            items.Add(entryOf(FileTexts.Move, () => Hold([entry.Item], moves: true)));
        }

        if (item.Allowed.HasFlag(FileActions.Rename))
        {
            items.Add(entryOf(
                FileTexts.Rename, () => _desk.WorkAsync(FileWork.Rename, token => RenameAsync(entry.Item, token))));
        }

        if (item.Allowed.HasFlag(FileActions.Share))
        {
            items.Add(entryOf(
                FileTexts.Share, () => _desk.WorkAsync(FileWork.Share, token => ShareAsync([entry.Item], token))));
        }

        if (items.Count > 0)
        {
            sections.Add(items);
        }

        if (item.Allowed.HasFlag(FileActions.Delete))
        {
            sections.Add(
            [
                new(
                    FileTexts.Delete,
                    new AsyncRelayCommand(
                        () => _desk.WorkAsync(FileWork.Delete, token => DeleteAsync([entry.Item], token))),
                    IsDestructive: true),
            ]);
        }

        return sections;

        static ShelfMenuItem entryOf(string text, Func<Task> run) => new(text, new AsyncRelayCommand(run));
    }

    private Task OpenAsync(FileEntryViewModel entry, CancellationToken cancellationToken)
    {
        if (IsSelecting)
        {
            entry.IsTicked = !entry.IsTicked;
            ShowSelection();
            return Task.CompletedTask;
        }

        var location = entry.Item.Location;
        return entry.Item.Kind == FileItemKind.Folder
            ? _navigator.PushAsync(
                new FolderPageViewModel(_desk, location, entry.Name, _navigator, Log), cancellationToken)
            : _desk.PreviewAsync(location);
    }

    [RelayCommand]
    private void ToggleSelect() => SetSelecting(!IsSelecting && Entries.Count > 0);

    private void SetSelecting(bool selecting)
    {
        if (!selecting)
        {
            foreach (var entry in _known.Values)
            {
                entry.IsTicked = false;
            }
        }

        IsSelecting = selecting;
        SelectText = selecting ? FileTexts.Done : Entries.Count > 0 ? FileTexts.Select : string.Empty;
        ShowSelection();
    }

    private void ShowSelection()
    {
        // While a work shows itself its bar stands alone, so that its Cancel can be tapped.
        if (!IsSelecting || _desk.RunText.Length > 0)
        {
            SelectionActions = [];
            return;
        }

        var ticked = Entries.Where(entry => entry.IsTicked).Select(entry => entry.Item).ToList();
        bool all(FileActions action) => ticked.Count > 0 && ticked.All(item => item.Allowed.HasFlag(action));
        ShelfMenuItem action(string text, FileActions needs, Func<Task> run, bool destructive = false)
        {
            var allowed = all(needs);
            return new(text, new AsyncRelayCommand(run, () => allowed), IsDestructive: destructive);
        }

        SelectionActions =
        [
            action(FileTexts.Copy, FileActions.Copy, () => Hold(ticked, moves: false)),
            action(FileTexts.Move, FileActions.Move, () => Hold(ticked, moves: true)),
            action(
                FileTexts.Share,
                FileActions.Share,
                () => _desk.WorkAsync(FileWork.Share, token => ShareAsync(ticked, token))),
            action(
                FileTexts.Delete,
                FileActions.Delete,
                () => _desk.WorkAsync(FileWork.Delete, token => DeleteAsync(ticked, token)),
                destructive: true),
        ];
    }

    private Task Hold(IReadOnlyList<FileItem> items, bool moves)
    {
        _desk.Hold(_folder, items, moves);
        SetSelecting(false);
        return Task.CompletedTask;
    }

    private void ShowBar() => Bar = FileBar.Of(_desk, _loaded && _changeable ? _put : null);

    private void OnStale(object? sender, EventArgs e) => ReadAgain();

    private void ReadAgain() => Reading = Task.WhenAll(Reading, ReadAsync(CancellationToken.None));

    private void OnDeskChanged(object? sender, PropertyChangedEventArgs e)
    {
        ShowBar();
        if (e.PropertyName == nameof(FileDesk.RunText))
        {
            ShowSelection();
        }

        if (e.PropertyName == nameof(FileDesk.Refusal))
        {
            OnPropertyChanged(nameof(Refusal));
        }
    }
}
