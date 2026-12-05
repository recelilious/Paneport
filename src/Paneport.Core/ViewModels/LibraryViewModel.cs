// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Diagnostics;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The Library page: the titles in the library, each of which opens its Title details page.
/// </summary>
public sealed partial class LibraryViewModel : PageViewModel
{
    private readonly ILibraryService _library;
    private readonly INavigator _navigator;
    private readonly GameServices? _games;
    private readonly CrashRecordStore? _crashRecords;
    private readonly Func<PageViewModel>? _jitSetup;
    private bool _loaded;
    /// <summary>Creates the page.</summary>
    /// <param name="library">The library's titles.</param>
    /// <param name="navigator">Opens a title's page.</param>
    /// <param name="log">The log.</param>
    /// <param name="games">The services of the games, or null where there are none.</param>
    /// <param name="crashRecords">The previous run's crash record, or null where there is none.</param>
    /// <param name="jitSetup">Makes the JIT setup page, which a title's page offers.</param>
    public LibraryViewModel(
        ILibraryService library,
        INavigator navigator,
        ILog log,
        GameServices? games = null,
        CrashRecordStore? crashRecords = null,
        Func<PageViewModel>? jitSetup = null)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(navigator);
        _library = library;
        _navigator = navigator;
        _games = games;
        _crashRecords = crashRecords;
        _jitSetup = jitSetup;
    }

    /// <summary>Gets whether this build imports games.</summary>
    public bool CanAddGames => _games is not null;

    /// <summary>
    /// Gets the word that the previous launch left a crash record, or an empty text. It is said once.
    /// </summary>
    [ObservableProperty]
    public partial string CrashNotice { get; private set; } = string.Empty;

    /// <summary>Gets what the latest export says, or an empty text.</summary>
    [ObservableProperty]
    public partial string ExportStatus { get; private set; } = string.Empty;

    /// <summary>Gets whether a session was recorded that can be exported.</summary>
    [ObservableProperty]
    public partial bool CanExport { get; private set; }

    /// <summary>Gets the page's heading.</summary>
    public override string Header => "Library";

    /// <summary>Gets the titles, sorted by name.</summary>
    public ObservableCollection<TitleViewModel> Titles { get; } = [];

    /// <inheritdoc />
    protected override async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var titles = await _library.GetTitlesAsync(cancellationToken);

        Titles.Clear();
        foreach (var title in titles
            .OrderBy(title => title.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(title => title.Id.ToString(), StringComparer.Ordinal))
        {
            Titles.Add(new TitleViewModel(title));
        }

        Log.Write(
            LogLevel.Information,
            nameof(LibraryViewModel),
            string.Create(CultureInfo.InvariantCulture, $"Listed {Titles.Count} titles."));
        _loaded = true;
        CanExport = _games?.Records.List().Count > 0;
        if (_crashRecords is { NoticeDue: true })
        {
            CrashNotice = "The previous run of Paneport ended in a crash. Diagnostics shows what it recorded.";
            await _crashRecords.MarkNoticedAsync(cancellationToken);
        }
    }

    // A page that the shell returns to lists the titles again, since one may have been added or removed.
    /// <inheritdoc/>
    protected override void OnShown()
    {
        if (_loaded && _games is not null)
        {
            _ = LoadAsync(CancellationToken.None);
        }
    }

    /// <summary>Opens the Title details page of a title.</summary>
    /// <param name="title">The title to open.</param>
    /// <param name="cancellationToken">Cancels the page's load.</param>
    /// <returns>A task that completes when the page is shown.</returns>
    [RelayCommand]
    private Task OpenTitleAsync(TitleViewModel title, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(title);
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
}
