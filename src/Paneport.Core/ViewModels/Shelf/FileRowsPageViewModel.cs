// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Files;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// A page of the file manager that lists places as rows. Nothing can be put on it, so its bar only says what is
/// held or runs.
/// </summary>
public abstract partial class FileRowsPageViewModel : RowsPageViewModel, IRefusalSource
{
    private readonly Dictionary<string, PlainRowViewModel> _rows = [];
    private bool _loaded;
    private int _round;

    private protected FileRowsPageViewModel(FileDesk desk, INavigator navigator, ILog log)
        : base(log)
    {
        Desk = desk;
        Navigator = navigator;
    }

    /// <summary>Gets the bar at the bottom, or null.</summary>
    [ObservableProperty]
    public partial FileBar? Bar { get; private set; }

    /// <inheritdoc/>
    public string Refusal => Desk.Refusal;

    /// <inheritdoc/>
    public string RefusalTitle => FileTexts.NotDone;

    /// <inheritdoc/>
    public string RefusalButton => FileTexts.Ok;

    /// <inheritdoc/>
    public IRelayCommand DismissRefusalCommand => Desk.DismissRefusalCommand;

    private protected FileDesk Desk { get; }

    private protected INavigator Navigator { get; }

    // The readings that returns and works started, which nothing else awaits; tests do. A newer one shows in place of
    // an older one and does not end it, so this ends with the last of them.
    internal Task Reading { get; private set; } = Task.CompletedTask;

    /// <inheritdoc/>
    protected override Task OnLoadAsync(CancellationToken cancellationToken) => ReadAsync(cancellationToken);

    /// <inheritdoc/>
    protected override void OnShown()
    {
        Desk.PropertyChanged += OnDeskChanged;
        Desk.Stale += OnStale;
        Bar = FileBar.Of(Desk, null);
        OnPropertyChanged(nameof(Refusal));
        if (_loaded)
        {
            ReadAgain();
        }
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        Desk.PropertyChanged -= OnDeskChanged;
        Desk.Stale -= OnStale;
    }

    private protected abstract IReadOnlyList<RowGroup> GroupsOf(IReadOnlyList<FilePlace> places);

    // A row stays the same object while it says the same about the same thing.
    private protected PlainRowViewModel RowOf(
        string key, string name, Func<CancellationToken, Task> open, string value = "", string detail = "")
    {
        if (!_rows.TryGetValue(key, out var row) || row.Name != name)
        {
            _rows[key] = row = new PlainRowViewModel(name, RowKind.Page, new AsyncRelayCommand(open));
        }

        row.Value = value;
        row.Detail = detail;
        return row;
    }

    private async Task ReadAsync(CancellationToken cancellationToken)
    {
        var round = ++_round;
        try
        {
            var places = await Desk.Manager.PlacesAsync(cancellationToken);
            if (round == _round)
            {
                _loaded = true;
                Show(GroupsOf(places));
            }
        }
        catch (IOException exception)
        {
            // Every return reads again, after a first reading that failed too.
            _loaded = true;

            // The file manager's own sentence, which names no path.
            Desk.Refuse(exception.Message);
        }
    }

    private void OnStale(object? sender, EventArgs e) => ReadAgain();

    private void ReadAgain() => Reading = Task.WhenAll(Reading, ReadAsync(CancellationToken.None));

    private void OnDeskChanged(object? sender, PropertyChangedEventArgs e)
    {
        Bar = FileBar.Of(Desk, null);
        if (e.PropertyName == nameof(FileDesk.Refusal))
        {
            OnPropertyChanged(nameof(Refusal));
        }
    }
}
