// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Library;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The Downloads page: every download of the Steam library with its progress and the buttons that
/// fit its state, and why all of them wait when they do (S7.1.8,
/// <c>docs/design/library-and-downloads.md</c> sections 12 and 13).
/// </summary>
/// <remarks>
/// It follows the library while it is shown. Each download keeps its row object, so that a change
/// of progress changes the text of one row.
/// </remarks>
public sealed partial class DownloadsViewModel : PageViewModel
{
    /// <summary>What the page says when iOS gave no permission to download in the background.</summary>
    public const string NoBackgroundText = "Downloads stop when you leave Paneport. iOS did not allow them in the background.";

    private readonly SteamLibraryServices _steam;
    private readonly INavigator _navigator;
    private readonly Func<PageViewModel>? _jitSetup;
    private readonly SteamFollower _follower;
    private readonly Dictionary<uint, DownloadRowViewModel> _rows = [];

    /// <summary>Creates the page.</summary>
    /// <param name="steam">The Steam library and what goes with it.</param>
    /// <param name="navigator">Opens a title's page.</param>
    /// <param name="log">The log.</param>
    /// <param name="jitSetup">Makes the JIT setup page that a title's page opens, or null where the head has none.</param>
    public DownloadsViewModel(SteamLibraryServices steam, INavigator navigator, ILog log, Func<PageViewModel>? jitSetup = null)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(steam);
        ArgumentNullException.ThrowIfNull(navigator);
        _steam = steam;
        _navigator = navigator;
        _jitSetup = jitSetup;
        _follower = new SteamFollower(steam.Dispatcher, Refresh);
        Refresh();
    }

    /// <inheritdoc/>
    public override string Header => "Downloads";

    /// <summary>Gets the downloads in the order in which they run, then the paused and failed ones.</summary>
    public RangeObservableCollection<DownloadRowViewModel> Downloads { get; } = [];

    /// <summary>Gets why all downloads wait, such as a running game, or an empty text.</summary>
    [ObservableProperty]
    public partial string HoldText { get; private set; } = string.Empty;

    /// <summary>Gets the warning that downloads stop when the user leaves the app, or an empty text.</summary>
    [ObservableProperty]
    public partial string BackgroundText { get; private set; } = string.Empty;

    /// <summary>Gets what the page says when there is no download, or an empty text.</summary>
    [ObservableProperty]
    public partial string EmptyText { get; private set; } = string.Empty;

    /// <inheritdoc/>
    protected override void OnShown()
    {
        _follower.Activate();
        _steam.Library.Changed += _follower.Handler;
        Refresh();
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        _follower.Deactivate();
        _steam.Library.Changed -= _follower.Handler;
    }

    // What a row asks of the library. It gives the text that the row shows: empty when it worked.
    // Nothing here throws to the UI thread.
    internal async Task<string> RunAsync(string what, Func<ISteamLibrary, Task> action)
    {
        try
        {
            await action(_steam.Library);
            return string.Empty;
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(DownloadsViewModel), $"{what} failed with {exception.GetType().Name}.");
            return SteamTitleTexts.DidNotWork;
        }
    }

    internal async Task<string?> ResumeAsync(uint appId)
    {
        try
        {
            var answer = await _steam.Library.ResumeAsync(appId, CancellationToken.None);
            return answer.IsAccepted ? null : SteamTitleTexts.Refusal(answer);
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(DownloadsViewModel), $"Resuming failed with {exception.GetType().Name}.");
            return SteamTitleTexts.DidNotWork;
        }
    }

    internal Task OpenTitleAsync(uint appId, string name) =>
        _navigator.PushAsync(new SteamTitleDetailsViewModel(appId, name, _steam, Log, _navigator, _jitSetup), CancellationToken.None);

    // Reads the library's state afresh and shows it. It runs on the UI thread.
    private void Refresh()
    {
        var state = _steam.Library.State;
        HoldText = state.HoldReason ?? string.Empty;
        BackgroundText = state.RunsInBackground == false ? NoBackgroundText : string.Empty;
        EmptyText = state.Downloads.Count == 0 ? "No downloads. Open a game of your library and choose Install." : string.Empty;

        var desired = new List<DownloadRowViewModel>(state.Downloads.Count);
        var queued = 0;
        foreach (var download in state.Downloads)
        {
            if (!_rows.TryGetValue(download.AppId, out var row))
            {
                row = new DownloadRowViewModel(this, download.AppId, _steam);
                _rows[download.AppId] = row;
            }

            row.Update(download, download.Status == InstallStatus.Queued ? queued++ : -1);
            desired.Add(row);
        }

        foreach (var gone in _rows.Keys.Where(appId => state.Downloads.All(download => download.AppId != appId)).ToList())
        {
            _rows.Remove(gone);
        }

        for (var index = Downloads.Count - 1; index >= 0; index--)
        {
            if (!desired.Contains(Downloads[index]))
            {
                Downloads.RemoveAt(index);
            }
        }

        for (var index = 0; index < desired.Count; index++)
        {
            if (index < Downloads.Count && ReferenceEquals(Downloads[index], desired[index]))
            {
                continue;
            }

            var from = Downloads.IndexOf(desired[index]);
            if (from >= 0)
            {
                Downloads.Move(from, index);
            }
            else
            {
                Downloads.Insert(index, desired[index]);
            }
        }
    }
}
