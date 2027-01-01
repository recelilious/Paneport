// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Files;
using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// What the pages of the file manager share, one for the frame: the entries that are held to be copied or moved,
/// the work that runs, and what was refused. One work is under way at a time, from its plan to its end.
/// Everything runs on the UI thread.
/// </summary>
public sealed partial class FileDesk : ObservableObject
{
    // A work that is shorter shows nothing.
    private static readonly TimeSpan s_showsAfter = TimeSpan.FromMilliseconds(500);

    private const string LogSource = nameof(FileDesk);

    private readonly IUserDefaultsStore _defaults;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly ILog _log;
    private TaskCompletionSource? _dismissed;
    private Work? _work;
    private bool _busy;
    private bool _previews;

    internal FileDesk(
        FileManager manager,
        IFilePages pages,
        IUserDefaultsStore defaults,
        IUiDispatcher dispatcher,
        TimeProvider time,
        ILog log)
    {
        Manager = manager;
        Pages = pages;
        _defaults = defaults;
        _dispatcher = dispatcher;
        _time = time;
        _log = log;
    }

    // Raised after each work, however it ended, and when something else may have changed what a page shows.
    internal event EventHandler? Stale;

    /// <summary>Gets the entries that are to be copied or moved.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<FileItem> Held { get; private set; } = [];

    /// <summary>Gets whether the held entries are to be moved.</summary>
    public bool HeldMoves { get; private set; }

    /// <summary>Gets what the running work does and how far it is, or an empty text while there is nothing to show.</summary>
    [ObservableProperty]
    public partial string RunText { get; private set; } = string.Empty;

    /// <summary>Gets whether the work that shows can still be cancelled.</summary>
    [ObservableProperty]
    public partial bool RunCancels { get; private set; } = true;

    /// <summary>Gets why the latest work was not done, or an empty text.</summary>
    [ObservableProperty]
    public partial string Refusal { get; private set; } = string.Empty;

    // What the running work reports to, or null while nothing runs; tests report to it too.
    internal IProgress<FileProgress>? Reporting { get; private set; }

    internal FileManager Manager { get; }

    internal IFilePages Pages { get; }

    // Opens the page of a Steam title on the tab that the player is on; null where there is none.
    internal Func<uint, CancellationToken, Task>? OpenTitle { get; init; }

    // The folder that the held entries lie in.
    private FileLocation? HeldFrom { get; set; }

    internal void Hold(FileLocation from, IReadOnlyList<FileItem> items, bool moves)
    {
        HeldFrom = from;
        HeldMoves = moves;
        Held = [.. items];
    }

    // The held entries leave the desk, but only those that are meant: others may have come meanwhile.
    internal void Forget(IReadOnlyList<FileItem> meant)
    {
        if (ReferenceEquals(Held, meant))
        {
            DropHeld();
        }
    }

    internal void Refuse(string sentence)
    {
        _dismissed?.TrySetResult();
        _dismissed = null;
        Refusal = sentence;
    }

    // Completes when the player has read the refusal, or when the page that waits for it gives up.
    internal Task RefuseAsync(string sentence)
    {
        // The wait stands before the sentence shows, so that nothing can close the sentence too early.
        GiveUpWaiting();
        var dismissed = _dismissed = new TaskCompletionSource();
        Refusal = sentence;
        return WhileAskingAsync(asTrue(dismissed.Task));

        static async Task<bool> asTrue(Task task)
        {
            await task;
            return true;
        }
    }

    // While the player is asked something nothing shows of the work, and the half second counts anew afterwards.
    internal async Task<T> WhileAskingAsync<T>(Task<T> answer)
    {
        var work = _work;
        if (work is not null)
        {
            Rest(work);
        }

        try
        {
            return await answer;
        }
        finally
        {
            if (work is not null && ReferenceEquals(_work, work))
            {
                Count(work);
            }
        }
    }

    internal void GiveUpWaiting()
    {
        _dismissed?.TrySetResult();
        _dismissed = null;
    }

    // Does a work from its plan to its end; the token ends both. While one is under way, another tap starts nothing:
    // a quick second one goes unsaid, and one during a work that shows is told to wait.
    internal async Task WorkAsync(FileWork kind, Func<CancellationToken, Task> run)
    {
        if (_busy)
        {
            if (RunText.Length > 0)
            {
                Refuse(FileTexts.StillWorking);
            }

            return;
        }

        _busy = true;
        using var work = new Work(kind);
        _work = work;
        try
        {
            Count(work);
            await run(work.Cancel.Token);
        }
        catch (OperationCanceledException)
        {
            // Nothing was changed.
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, LogSource, $"A work failed with {exception.GetType().Name}.");
            Refuse(FileTexts.FailedWithType(exception.GetType().Name));
        }
        finally
        {
            Rest(work);
            _work = null;
            _busy = false;
            await PruneAsync();
            Stale?.Invoke(this, EventArgs.Empty);
        }
    }

    // Has the shown page read again when the app comes back to the front, where the Files app may have changed
    // files, and when a game or a download of a title begins or ends, which changes what may be done. The desk
    // lives as long as these do, so it never stops listening.
    internal void Watch(IAppPresence? presence, GameSessionController? game, SteamLibraryServices? steam)
    {
        if (presence is not null)
        {
            var was = presence.Current;
            presence.Changed += (_, _) =>
            {
                var back = was != AppPresence.Active && presence.Current == AppPresence.Active;
                was = presence.Current;
                if (back)
                {
                    ReadAgain();
                }
            };
        }

        if (game is not null)
        {
            var ran = FileManager.IsSessionPhase(game.Phase);
            game.PropertyChanged += (_, change) =>
            {
                var runs = FileManager.IsSessionPhase(game.Phase);
                if (change.PropertyName == nameof(GameSessionController.Phase) && runs != ran)
                {
                    ran = runs;
                    ReadAgain();
                }
            };
        }

        if (steam is not null)
        {
            // The library changes many times during a download, and on any thread.
            var downloading = downloadingIn(steam.Library);
            steam.Library.Changed += (_, _) => _dispatcher.Post(() =>
            {
                var now = downloadingIn(steam.Library);
                if (!now.SetEquals(downloading))
                {
                    downloading = now;
                    ReadAgain();
                }
            });
        }

        static HashSet<uint> downloadingIn(ISteamLibrary library) =>
            [.. library.State.Downloads.Select(download => download.AppId)];
    }

    // While a work is under way its end reads again.
    private void ReadAgain()
    {
        if (!_busy)
        {
            Stale?.Invoke(this, EventArgs.Empty);
        }
    }

    // Runs the plan of the work that is under way. It gives the result of a work that was done, and null for one
    // that was refused, which it says, or cancelled. Afterwards nothing shows any more.
    internal async Task<FileResult?> RunAsync(FilePlan plan, FileAnswer answer)
    {
        var work = _work!;
        var reports = Reporting = new Reports(this, work);
        work.IsNamed = true;
        Draw(work);
        try
        {
            var result = await Manager.RunAsync(plan, answer, reports, work.Cancel.Token);
            if (result.Refusal is { } refusal)
            {
                Refuse(refusal.Text);
                return null;
            }

            return result;
        }
        catch (OperationCanceledException) when (work.Cancel.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            Reporting = null;
            Rest(work);
        }
    }

    // Shows a file in iOS's own page. A second tap does not open a second one.
    internal async Task PreviewAsync(FileLocation file)
    {
        if (_previews)
        {
            return;
        }

        _previews = true;
        try
        {
            await Pages.PreviewAsync(await Manager.PathOfAsync(file, CancellationToken.None));
        }
        catch (IOException exception)
        {
            // The file manager's own sentence, which names no path.
            Refuse(exception.Message);
        }
        finally
        {
            _previews = false;
        }
    }

    // The language that the user chose for the programs, whose code page reads the old names of an archive,
    // if it has one. With none chosen the programs take the phone's, by which the file manager reads them
    // anyway.
    internal async Task<string?> ProgramLanguageAsync() =>
        (await _defaults.LoadAsync(CancellationToken.None)).Play?.Locale;

    // What is not where it was leaves the desk.
    internal async Task PruneAsync()
    {
        var held = Held;
        if (held.Count == 0 || HeldFrom is not { } from)
        {
            return;
        }

        HashSet<string> there;
        try
        {
            var listing = await Manager.ListAsync(from, CancellationToken.None);
            there = listing.Items.Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
        }
        catch (IOException)
        {
            there = [];
        }

        var left = held.Where(item => there.Contains(item.Name)).ToList();
        if (ReferenceEquals(held, Held) && left.Count < held.Count)
        {
            Held = left;
        }
    }

    // The alert gives the sentence that it showed: a newer one, which nobody has read, stays.
    [RelayCommand]
    private void DismissRefusal(string? read)
    {
        if (read is null || read == Refusal)
        {
            Refusal = string.Empty;
            GiveUpWaiting();
        }
    }

    [RelayCommand]
    private void CancelWork() => _work?.Cancel.Cancel();

    // The bar of the held entries also stands while a work is under way that has not shown itself yet, so its
    // Cancel ends that work too.
    [RelayCommand]
    private void ForgetHeld()
    {
        CancelWork();
        DropHeld();
    }

    private void DropHeld()
    {
        HeldFrom = null;
        Held = [];
    }

    // Begins the half second after which the work shows itself.
    private void Count(Work work)
    {
        var round = ++work.Round;
        work.Timer?.Dispose();
        work.Timer = _time.CreateTimer(
            _ => _dispatcher.Post(() => Show(work, round)), null, s_showsAfter, Timeout.InfiniteTimeSpan);
    }

    // The work shows nothing until it is counted again.
    private void Rest(Work work)
    {
        work.Round++;
        work.Timer?.Dispose();
        work.Timer = null;
        work.Shows = false;
        RunText = string.Empty;
        RunCancels = true;
    }

    private void Show(Work work, int round)
    {
        if (ReferenceEquals(_work, work) && work.Round == round)
        {
            work.Shows = true;
            Draw(work);
        }
    }

    private void Draw(Work work)
    {
        if (ReferenceEquals(_work, work) && work.Shows)
        {
            RunCancels = work.Cancels;
            RunText = !work.IsNamed ? FileTexts.GettingReady
                : work.Percent < 0 ? FileTexts.Working(work.Kind)
                : FileTexts.Working(work.Kind, work.Percent);
        }
    }

    private sealed class Work(FileWork kind) : IDisposable
    {
        public FileWork Kind { get; } = kind;

        public CancellationTokenSource Cancel { get; } = new();

        public ITimer? Timer { get; set; }

        public int Round { get; set; }

        public bool Shows { get; set; }

        // Whether the bar says what the work does. Before its run the player may still be asked whether files are to
        // go. What an import waits for, such as a file in the cloud, is on its way from the start.
        public bool IsNamed { get; set; } = kind == FileWork.Import;

        public int Percent { get; set; } = -1;

        public bool Cancels { get; set; } = true;

        // What was posted last, which only the worker reads and writes.
        public int Posted { get; set; } = -1;

        public bool PostedTooLate { get; set; }

        public void Dispose()
        {
            Timer?.Dispose();
            Cancel.Dispose();
        }
    }

    // The file manager reports on its worker thread, for each file; only news is posted: a new percentage, or
    // that a cancel is not taken any more.
    private sealed class Reports(FileDesk desk, Work work) : IProgress<FileProgress>
    {
        public void Report(FileProgress value)
        {
            var percent = value.Total > 0 ? (int)Math.Clamp(value.Done * 100d / value.Total, 0, 100) : -1;
            var tooLate = !value.CanCancel && !work.PostedTooLate;
            if (percent != work.Posted || tooLate)
            {
                work.Posted = percent;
                work.PostedTooLate |= tooLate;
                var cancels = !work.PostedTooLate;
                desk._dispatcher.Post(() =>
                {
                    work.Percent = percent;
                    work.Cancels = cancels;
                    desk.Draw(work);
                });
            }
        }
    }
}
