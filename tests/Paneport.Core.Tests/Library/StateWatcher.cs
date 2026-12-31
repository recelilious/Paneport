// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Library;

namespace Paneport.Core.Tests.Library;

// Waits for the state of a library, or of its queue, to show something. It follows the Changed
// events, so no test sleeps; the timeout only ends a test that would never finish. The queue's own
// events are not delayed by the clock, which the published progress is.
internal sealed class StateWatcher : IDisposable
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(60);

    private readonly SteamLibrary _library;
    private TaskCompletionSource _signal = New();
    private int _changes;

    public StateWatcher(SteamLibrary library)
    {
        _library = library;
        _library.Changed += OnChanged;
        _library.Queue.Changed += OnQueueChanged;
    }

    // How many times the library raised Changed since the watcher was made.
    public int Changes => Volatile.Read(ref _changes);

    public Task<SteamLibraryState> WhenAsync(Func<SteamLibraryState, bool> predicate, string what = "the state") =>
        WaitAsync(() => _library.State, predicate, what);

    // Waits until the account's list shows the title. The first sync brings the list, beside whatever the
    // test does meanwhile, and until then a title that is not installed is not in the state at all.
    public Task<SteamLibraryState> WhenListedAsync(uint appId) =>
        WhenAsync(state => state.TitleOf(appId) is { IsOwned: true }, "the account's list");

    // Waits until the queue's entries show something, as they are at that moment.
    public Task<IReadOnlyList<EntryView>> WhenQueueAsync(Func<IReadOnlyList<EntryView>, bool> predicate, string what = "the queue") =>
        WaitAsync(_library.Queue.Snapshot, predicate, what);

    // Waits until a download has written this many bytes.
    public Task<IReadOnlyList<EntryView>> WhenWrittenAsync(uint appId, long bytes) =>
        WhenQueueAsync(views => views.Any(view => view.AppId == appId && view.Written >= bytes), $"{bytes} written bytes");

    public void Dispose()
    {
        _library.Changed -= OnChanged;
        _library.Queue.Changed -= OnQueueChanged;
    }

    private static TaskCompletionSource New() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private async Task<T> WaitAsync<T>(Func<T> read, Func<T, bool> predicate, string what)
    {
        using var timeout = new CancellationTokenSource(s_timeout);
        try
        {
            while (true)
            {
                var signal = Volatile.Read(ref _signal);
                var value = read();
                if (predicate(value))
                {
                    return value;
                }

                await signal.Task.WaitAsync(timeout.Token);
            }
        }
        catch (OperationCanceledException)
        {
            var queue = string.Join("; ", _library.Queue.Snapshot().Select(view => $"app {view.AppId} {view.Status} {view.Written}/{view.Total} note={view.Note}"));
            throw new TimeoutException($"{what} never showed what the test waited for. Queue: {queue}");
        }
    }

    private void OnChanged(object? sender, EventArgs e)
    {
        Interlocked.Increment(ref _changes);
        Wake();
    }

    private void OnQueueChanged(ChangeKind kind, uint appId) => Wake();

    private void Wake() => Interlocked.Exchange(ref _signal, New()).TrySetResult();
}
