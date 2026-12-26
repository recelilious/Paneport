// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// The pages of one tab, and the navigator that they get (<c>docs/design/native-pages.md</c> section 3).
/// Only the top page of a shown stack follows its sources. Everything runs on the UI thread.
/// </summary>
/// <remarks>
/// UIKit owns the animation and the swipe back: it follows <see cref="Pushed"/> and <see cref="WentBack"/>,
/// and calls <see cref="NoteGone"/> after the player went back. The first page loads when the stack
/// is first shown, a pushed page at once, and a page that goes away has its load cancelled.
/// </remarks>
[SuppressMessage("Naming", "CA1711", Justification = "It is the stack of one tab's pages.")]
public sealed class PageStack : INavigator
{
    private readonly ILog _log;
    private readonly List<Entry> _entries;
    private bool _shown;

    /// <summary>Creates a hidden stack.</summary>
    /// <param name="root">The tab's first page.</param>
    /// <param name="log">The log.</param>
    public PageStack(PageViewModel root, ILog log)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(log);
        _log = log;
        _entries = [new Entry(root)];
    }

    /// <summary>Raised after a page was put on top; UIKit pushes its controller.</summary>
    public event EventHandler<PageViewModel>? Pushed;

    /// <summary>Raised after the stack itself took pages away, with the page that is on top now; UIKit pops to it.</summary>
    public event EventHandler<PageViewModel>? WentBack;

    /// <summary>Raised after a page was pushed or pages went away, when the stack is in its new state.</summary>
    public event EventHandler? TopChanged;

    /// <summary>Gets the page on top.</summary>
    public PageViewModel Top => _entries[^1].Page;

    /// <summary>Gets the pages, the tab's first page first.</summary>
    public IReadOnlyList<PageViewModel> Pages => [.. _entries.Select(entry => entry.Page)];

    /// <inheritdoc/>
    public Task PushAsync(PageViewModel page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_shown)
        {
            Top.NotifyHidden();
        }

        var entry = new Entry(page);
        _entries.Add(entry);
        Pushed?.Invoke(this, page);
        if (_shown)
        {
            page.NotifyShown();
        }

        _log.Write(LogLevel.Information, nameof(PageStack), $"Opened {page.GetType().Name}.");
        TopChanged?.Invoke(this, EventArgs.Empty);
        return LoadAsync(entry, cancellationToken);
    }

    /// <inheritdoc/>
    public void GoBackFrom(PageViewModel page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_entries.Count > 1 && ReferenceEquals(Top, page))
        {
            TakeAway([_entries[^1]]);
            WentBack?.Invoke(this, Top);
        }
    }

    /// <summary>Takes away what UIKit has already popped, by a swipe or the back button.</summary>
    /// <param name="pages">The pages that went. One that was opened since then stays, also on top of them.</param>
    public void NoteGone(IReadOnlyCollection<PageViewModel> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        TakeAway([.. _entries.Skip(1).Where(entry => pages.Contains(entry.Page))]);
    }

    /// <summary>Goes back to the tab's first page.</summary>
    public void GoToRoot()
    {
        if (_entries.Count > 1)
        {
            TakeAway(_entries[1..]);
            WentBack?.Invoke(this, Top);
        }
    }

    /// <summary>Tells the stack that its tab is on the screen.</summary>
    /// <returns>A task that completes when the first page has loaded, where this is its first showing.</returns>
    public Task ShowAsync()
    {
        if (_shown)
        {
            return Task.CompletedTask;
        }

        _shown = true;
        Top.NotifyShown();
        var root = _entries[0];
        return root.LoadStarted ? Task.CompletedTask : LoadAsync(root, CancellationToken.None);
    }

    /// <summary>Tells the stack that its tab left the screen.</summary>
    public void Hide()
    {
        if (_shown)
        {
            _shown = false;
            Top.NotifyHidden();
        }
    }

    private void TakeAway(List<Entry> gone)
    {
        var takesTop = gone.Contains(_entries[^1]);
        if (takesTop && _shown)
        {
            Top.NotifyHidden();
        }

        _entries.RemoveAll(gone.Contains);
        foreach (var entry in gone)
        {
            entry.Load?.Cancel();
        }

        if (!takesTop)
        {
            return;
        }

        if (_shown)
        {
            Top.NotifyShown();
        }

        _log.Write(LogLevel.Information, nameof(PageStack), $"Went back to {Top.GetType().Name}.");
        TopChanged?.Invoke(this, EventArgs.Empty);
    }

    // A cancelled load is a normal end: the page is gone, or a newer navigation replaced it.
    private static async Task LoadAsync(Entry entry, CancellationToken cancellationToken)
    {
        entry.LoadStarted = true;
        using var load = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        entry.Load = load;
        try
        {
            await entry.Page.LoadAsync(load.Token);
        }
        catch (OperationCanceledException) when (load.IsCancellationRequested)
        {
            // The page needs no data.
        }
        finally
        {
            entry.Load = null;
        }
    }

    private sealed class Entry(PageViewModel page)
    {
        public PageViewModel Page { get; } = page;

        public CancellationTokenSource? Load { get; set; }

        public bool LoadStarted { get; set; }
    }
}
