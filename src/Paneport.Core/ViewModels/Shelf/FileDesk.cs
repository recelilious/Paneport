// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Files;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Core.Settings;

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
    private Run? _run;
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

    // Raised after each work, however it ended.
    internal event EventHandler? Worked;

    /// <summary>Gets the entries that are to be copied or moved.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<FileItem> Held { get; private set; } = [];

    /// <summary>Gets whether the held entries are to be moved.</summary>
    public bool HeldMoves { get; private set; }

    /// <summary>Gets what the running work does and how far it is, or an empty text while there is nothing to show.</summary>
    [ObservableProperty]
    public partial string RunText { get; private set; } = string.Empty;

    /// <summary>Gets why the latest work was not done, or an empty text.</summary>
    [ObservableProperty]
    public partial string Refusal { get; private set; } = string.Empty;

    internal FileManager Manager { get; }

    internal IFilePages Pages { get; }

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
            ForgetHeld();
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
        Refuse(sentence);
        _dismissed = new TaskCompletionSource();
        return _dismissed.Task;
    }

    internal void GiveUpWaiting()
    {
        _dismissed?.TrySetResult();
        _dismissed = null;
    }

    // Does a work from its plan to its end. While one is under way, another tap starts nothing: a quick second one
    // goes unsaid, and one during a work that shows is told to wait.
    internal async Task WorkAsync(Func<Task> work)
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
        try
        {
            await work();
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
            _busy = false;
            await PruneAsync();
            Worked?.Invoke(this, EventArgs.Empty);
        }
    }

    // Runs a plan. It gives the result of a work that was done, and null for one that was refused, which it says,
    // or cancelled.
    internal async Task<FileResult?> RunAsync(FilePlan plan, FileAnswer answer)
    {
        using var run = new Run(plan.Work);
        _run = run;
        using var timer = _time.CreateTimer(
            _ => _dispatcher.Post(() => Show(run)), null, s_showsAfter, Timeout.InfiniteTimeSpan);
        try
        {
            var result = await Manager.RunAsync(plan, answer, new Reports(this, run), run.Cancel.Token);
            if (result.Refusal is { } refusal)
            {
                Refuse(refusal.Text);
                return null;
            }

            return result;
        }
        catch (OperationCanceledException) when (run.Cancel.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            _run = null;
            RunText = string.Empty;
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

    // The language of the user's programs, whose code page reads the old names of an archive.
    internal async Task<string> ProgramLanguageAsync() =>
        (await _defaults.LoadAsync(CancellationToken.None)).Play?.Locale ?? AppSettings.Default.Locale;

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

    [RelayCommand]
    private void DismissRefusal()
    {
        Refusal = string.Empty;
        GiveUpWaiting();
    }

    [RelayCommand]
    private void CancelWork() => _run?.Cancel.Cancel();

    [RelayCommand]
    private void ForgetHeld()
    {
        HeldFrom = null;
        Held = [];
    }

    private void Show(Run run)
    {
        if (ReferenceEquals(_run, run))
        {
            run.Shows = true;
            Draw(run);
        }
    }

    private void Draw(Run run)
    {
        if (ReferenceEquals(_run, run) && run.Shows)
        {
            RunText = run.Percent < 0 ? FileTexts.Working(run.Work) : FileTexts.Working(run.Work, run.Percent);
        }
    }

    private sealed class Run(FileWork work) : IDisposable
    {
        public FileWork Work { get; } = work;

        public CancellationTokenSource Cancel { get; } = new();

        public bool Shows { get; set; }

        public int Percent { get; set; } = -1;

        // The latest percentage that was posted, which only the worker reads and writes.
        public int Posted { get; set; } = -1;

        public void Dispose() => Cancel.Dispose();
    }

    // The file manager reports on its worker thread, for each file; only a new percentage is posted.
    private sealed class Reports(FileDesk desk, Run run) : IProgress<FileProgress>
    {
        public void Report(FileProgress value)
        {
            var percent = value.Total > 0 ? (int)Math.Clamp(value.Done * 100d / value.Total, 0, 100) : -1;
            if (percent != run.Posted)
            {
                run.Posted = percent;
                desk._dispatcher.Post(() =>
                {
                    run.Percent = percent;
                    desk.Draw(run);
                });
            }
        }
    }
}
