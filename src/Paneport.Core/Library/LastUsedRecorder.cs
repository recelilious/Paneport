// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Sessions;
using Paneport.Core.Steam;

namespace Paneport.Core.Library;

/// <summary>
/// Writes when titles are used, for as long as the app runs and whichever page is shown
/// (<c>docs/design/native-pages.md</c> section 7). The head creates one for the life of the app.
/// </summary>
public sealed class LastUsedRecorder
{
    private readonly Lock _lock = new();
    private readonly ILastUsedStore _store;
    private readonly ISteamLibrary? _library;
    private IReadOnlyList<SteamTitle> _titles = [];

    /// <summary>Starts recording.</summary>
    /// <param name="store">Where the times are kept.</param>
    /// <param name="library">The Steam library, or null where there is none.</param>
    /// <param name="controller">The launch flow, or null where no game starts.</param>
    /// <param name="steam">The session whose account can change, or null where there is none.</param>
    public LastUsedRecorder(
        ILastUsedStore store,
        ISteamLibrary? library = null,
        GameSessionController? controller = null,
        ISteamService? steam = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
        _library = library;
        if (controller is not null)
        {
            controller.Started += (_, config) => _ = _store.PlayedAsync(config.Id);
        }

        if (library is not null)
        {
            _titles = library.State.Titles;
            library.Changed += OnLibraryChanged;
            library.AddSignOutStep(ForgetAbsentAsync);

            // Another account logs on without a sign-out when Steam refused the last one's sign-in.
            if (steam is not null)
            {
                steam.AccountChanged += (_, _) => _ = ForgetAbsentAsync(CancellationToken.None);
            }
        }
    }

    // It comes on any thread and up to four times a second. A title that did not change keeps its
    // object, so most comparisons are of references.
    private void OnLibraryChanged(object? sender, EventArgs e)
    {
        List<TitleId> arrived = [];
        lock (_lock)
        {
            var before = _titles;
            var now = _library!.State.Titles;
            _titles = now;
            if (ReferenceEquals(before, now))
            {
                return;
            }

            Dictionary<uint, SteamTitle>? byId = null;
            for (var index = 0; index < now.Count; index++)
            {
                var title = now[index];
                var old = index < before.Count ? before[index] : null;
                if (ReferenceEquals(old, title))
                {
                    continue;
                }

                if (old?.AppId != title.AppId)
                {
                    byId ??= before.ToDictionary(static each => each.AppId);
                    old = byId.GetValueOrDefault(title.AppId);
                }

                // A title that is new in the list was not "not installed" before.
                if (old is { IsInstalled: false } && title.IsInstalled)
                {
                    arrived.Add(title.Id);
                }
            }
        }

        foreach (var id in arrived)
        {
            _ = _store.ArrivedAsync(id);
        }
    }

    private async Task ForgetAbsentAsync(CancellationToken cancellationToken)
    {
        await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        var installed = _library!.State.Titles.Where(title => title.IsInstalled).Select(title => title.AppId).ToHashSet();
        var absent = _store.Snapshot.Keys
            .Where(id => id.SteamAppId is { } appId && !installed.Contains(appId))
            .ToList();
        await _store.ForgetAsync(absent).ConfigureAwait(false);
    }
}
