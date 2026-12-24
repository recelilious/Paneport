// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The search: the shelf's rows in one list by name (<c>docs/design/native-pages.md</c> section 5). It
/// leaves the shelf's choice of the source alone and follows its switch for tools.
/// </summary>
public sealed partial class ShelfSearchViewModel : PageViewModel
{
    private readonly ShelfCatalog _catalog;
    private readonly Action<bool> _listener;
    private bool _shown;

    internal ShelfSearchViewModel(ShelfCatalog catalog, ILog log)
        : base(log)
    {
        _catalog = catalog;
        _listener = OnCatalog;
    }

    /// <inheritdoc/>
    public override string Header => ShelfTexts.Search;

    /// <summary>Gets what the empty field says.</summary>
    public string Prompt { get; } = ShelfTexts.SearchPrompt;

    /// <summary>Gets the names of the scopes, in the order of <see cref="ShelfScope"/>.</summary>
    public IReadOnlyList<string> ScopeNames { get; } = [ShelfTexts.ScopeAll, ShelfTexts.ScopeOnDevice, ShelfTexts.ScopeNotDownloaded];

    /// <summary>Gets or sets the text that is looked for.</summary>
    [ObservableProperty]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>Gets or sets where the search looks.</summary>
    [ObservableProperty]
    public partial ShelfScope Scope { get; set; }

    /// <summary>Gets the rows that match, by name. It is replaced only when the rows or their order change.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ShelfRowViewModel> Results { get; private set; } = [];

    /// <summary>Gets the sentence for no result, or an empty text while there are results or the page has not loaded.</summary>
    [ObservableProperty]
    public partial string NoResultText { get; private set; } = string.Empty;

    /// <summary>Gets why the latest request was refused, for an alert, or an empty text.</summary>
    [ObservableProperty]
    public partial string Refusal { get; private set; } = string.Empty;

    /// <summary>Gets the alert's heading, which belongs to the latest <see cref="Refusal"/>.</summary>
    public string RefusalTitle => _catalog.RefusalTitle;

    /// <summary>Gets the alert's button, which runs <see cref="DismissRefusalCommand"/>.</summary>
    public string RefusalButton { get; } = ShelfTexts.Ok;

    /// <inheritdoc/>
    protected override Task OnLoadAsync(CancellationToken cancellationToken) => _catalog.LoadAsync(cancellationToken);

    /// <inheritdoc/>
    protected override void OnShown()
    {
        _shown = true;
        _catalog.Attach(_listener);
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        _shown = false;
        _catalog.Detach(_listener);
    }

    partial void OnTextChanged(string value) => FindAgain();

    partial void OnScopeChanged(ShelfScope value) => FindAgain();

    // A hidden page finds again when it is shown.
    private void FindAgain()
    {
        if (_shown)
        {
            OnCatalog(arranged: true);
        }
    }

    private void OnCatalog(bool arranged)
    {
        Refusal = _catalog.Refusal;
        if (!arranged || !_catalog.IsLoaded)
        {
            return;
        }

        var search = new SearchWords(Text);
        var showsTools = _catalog.Preferences.ShowsTools;
        var found = _catalog.Rows
            .Where(row => (showsTools || !row.IsOther)
                && (Scope == ShelfScope.All || row.OnDevice == (Scope == ShelfScope.OnDevice))
                && search.AreIn(row))
            .ToList();
        found.Sort(ShelfViewModel.ByName);
        if (!found.SequenceEqual(Results))
        {
            Results = found;
        }

        NoResultText = found.Count > 0 ? string.Empty
            : search.Text.Length > 0 ? ShelfTexts.NothingFound(search.Text)
            : ShelfTexts.NothingInScope;
    }

    [RelayCommand]
    private void DismissRefusal() => _catalog.DismissRefusal();
}
