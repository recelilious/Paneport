// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Foundation;
using Microsoft.Win32.SafeHandles;
using Paneport.Core.Gates;
using Paneport.Core.Logging;
using Paneport.Core.ViewModels;
using Paneport.UI.Views;

namespace Paneport.DeviceTest;

// The simulator walk of C-0011 section 4: it opens every page that the shell and the developer menu
// list, waits until each one is laid out, and reports what went wrong. It runs only when the launch
// asks for it with the argument --page-walk, which no launch from the home screen can pass, and the
// ios job asks for it in the iOS simulator (eng/mac/walk-pages.sh). Pages of gates are opened, not
// started, except the Overlay gate's, which opening starts on a device too. A page is announced
// before it opens, so that the last line names the page that ended the app. Each line goes to a file,
// from which eng/mac/walk-pages.sh takes its verdict, and to standard output. The walk never handles
// an exception of the dispatcher or of a layout pass: those end the app, as they do in a normal
// launch (C-0010 section 2).
internal sealed class PageWalk
{
    private const string Argument = "--page-walk";
    private const string PlantArgument = "--page-walk-plant=";

    // A page's load, and then its layout, may each take this long. It is generous, because a busy
    // runner is slow after the first boot of a new simulated iPhone. eng/mac/walk-pages.sh has the
    // outer limit, which also ends a walk whose UI thread is blocked.
    private static readonly TimeSpan s_stepLimit = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan s_pollInterval = TimeSpan.FromMilliseconds(50);

    // How long a page stays open once it is laid out, so that its timers and late bindings run:
    // Diagnostics follows a sample a second.
    private static readonly TimeSpan s_stay = TimeSpan.FromMilliseconds(1200);

    // The file of the walk's lines, in the app's caches folder (C-0004 section 4). What the app writes
    // to standard output just before it ends with exit status 0 can be lost on its way through
    // `simctl launch --console`, so eng/mac/walk-pages.sh reads this file instead.
    private const string LinesFileName = "page-walk.txt";

    private readonly SignalGateRecordStore _signalGateRecords;
    private readonly ILog _log;
    private readonly string? _plant;
    private readonly Action<string> _write;
    private readonly string _linesPath;
    private int _linesFile = -1;
    private bool _linesFileFailed;
    private bool _started;
    private bool _signalGateRecordPlanted;
    private int _pages;
    private int _failed;

    private PageWalk(string cachesFolder, SignalGateRecordStore signalGateRecords, ILog log, string? plant)
    {
        _linesPath = Path.Combine(cachesFolder, LinesFileName);
        _signalGateRecords = signalGateRecords;
        _log = log;
        _plant = plant;

        // Standard output itself: the console of .NET for iOS writes to the system log instead.
        // It stays open for the life of the app.
        var stream = new FileStream(new SafeFileHandle(1, ownsHandle: false), FileAccess.Write, bufferSize: 0);
        _write = new StreamWriter(stream) { AutoFlush = true }.WriteLine;
    }

    // Starts the walk with the shell's view when the launch asks for one; otherwise does nothing.
    public static void StartIfAsked(
        Application application, string cachesFolder, SignalGateRecordStore signalGateRecords, ILog log)
    {
        var arguments = NSProcessInfo.ProcessInfo.Arguments;
        var plant = arguments
            .FirstOrDefault(argument => argument.StartsWith(PlantArgument, StringComparison.Ordinal))?[PlantArgument.Length..];
        if (plant is null && !arguments.Contains(Argument))
        {
            return;
        }

        if (plant is not null)
        {
            PlantedPageViewModel.Register(application, plant);
        }

        var walk = new PageWalk(cachesFolder, signalGateRecords, log, plant);

        Control.LoadedEvent.AddClassHandler<MainView>((view, _) => walk.Start(view));
    }

    // Once: the view loads again when iOS connects the scene again.
    private void Start(MainView view)
    {
        if (!_started)
        {
            _started = true;
            _ = RunAsync(view);
        }
    }

    private async Task RunAsync(MainView view)
    {
        try
        {
            if (view.DataContext is not ShellViewModel shell || TopLevel.GetTopLevel(view) is not { } topLevel)
            {
                throw new InvalidOperationException("The shell's view has no shell or no top level.");
            }

            // The head starts the shell once its view is on screen, which loads the first page.
            if (!await WaitUntilAsync(() => shell.StartCommand.ExecutionTask is { IsCompleted: true }))
            {
                throw new TimeoutException("The shell did not start.");
            }

            if (_plant is not null)
            {
                var planted = PlantedPageViewModel.Create(_plant, shell, _log);
                await VisitAsync(shell, topLevel, planted.Header, () => shell.PushAsync(planted, CancellationToken.None));
            }
            else
            {
                foreach (var section in shell.Sections)
                {
                    await VisitAsync(shell, topLevel, section.Name, () => shell.OpenSectionCommand.ExecuteAsync(section.Section));
                }
            }
        }
        catch (Exception exception)
        {
            _failed++;
            Print($"FAIL the walk itself: {Describe(exception)}");
        }

        Print($"done: {_pages} pages, {_failed} failed");
    }

    // Opens one page and prints its result, then the entries of a developer menu, each on top of it.
    private async Task VisitAsync(ShellViewModel shell, TopLevel topLevel, string name, Func<Task> open)
    {
        var before = shell.CurrentPage;
        _pages++;
        Print($"opening {name}");
        string? failure;
        try
        {
            await open().WaitAsync(s_stepLimit);
            failure = ReferenceEquals(shell.CurrentPage, before)
                ? "the shell did not open the page"
                : await InspectAsync(topLevel, shell.CurrentPage);
        }
        catch (Exception exception)
        {
            failure = Describe(exception);
        }

        if (failure is null)
        {
            Print($"ok {name}");
        }
        else
        {
            _failed++;
            Print($"FAIL {name}: {failure}");
        }

        if (shell.CurrentPage is not DeveloperMenuViewModel menu || ReferenceEquals(menu, before))
        {
            return;
        }

        foreach (var entry in menu.Entries)
        {
            var entryName = $"{name} > {entry.Title}";
            await VisitAsync(shell, topLevel, entryName, () => menu.OpenCommand.ExecuteAsync(entry));
            var isSignalGate = shell.CurrentPage is SignalGateViewModel;
            GoBackTo(shell, menu);
            if (isSignalGate)
            {
                await VisitWithRecordAsync(shell, topLevel, entryName, () => menu.OpenCommand.ExecuteAsync(entry));
                GoBackTo(shell, menu);
            }
        }
    }

    private static void GoBackTo(ShellViewModel shell, PageViewModel page)
    {
        while (!ReferenceEquals(shell.CurrentPage, page) && shell.CanGoBack)
        {
            shell.GoBackCommand.Execute(null);
        }
    }

    // Opens the signal gate page a second time, with a planted record of a run that did not end, and takes
    // the record away again. A record that is already there, as in a simulator of a developer, is kept:
    // the first visit then showed it.
    private async Task VisitWithRecordAsync(ShellViewModel shell, TopLevel topLevel, string name, Func<Task> open)
    {
        if (await _signalGateRecords.ReadAsync(CancellationToken.None) != SignalGateRecordReading.None)
        {
            return;
        }

        var now = TimeProvider.System.GetUtcNow();
        await _signalGateRecords.SaveAsync(new SignalGateRecord(
            "planted by the page walk",
            "planted by the page walk",
            now,
            now,
            SignalGate.ShortDuration,
            SignalGateRunStatus.Running,
            new SignalGateCounters(),
            null));
        _signalGateRecordPlanted = true;
        try
        {
            await VisitAsync(shell, topLevel, $"{name}, with a record", open);
        }
        finally
        {
            _signalGateRecordPlanted = false;
            DeletePlantedRecord();
        }
    }

    private void DeletePlantedRecord()
    {
        try
        {
            _signalGateRecords.Delete();
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, nameof(PageWalk), $"Deleting the planted signal gate record failed with {exception.GetType().Name}.");
        }
    }

    // What is wrong with an open page, or null. A page without a view template gets Avalonia's
    // fallback, its type's name as text, and a view whose template throws inside the shell's binding
    // leaves the page blank with a warning in the log (ViewTemplates), so neither ends the app.
    private async Task<string?> InspectAsync(TopLevel topLevel, PageViewModel page)
    {
        ContentPresenter? presenterOf() => topLevel.GetVisualDescendants()
            .OfType<ContentPresenter>()
            .FirstOrDefault(presenter => ReferenceEquals(presenter.Content, page));

        bool isLaidOut() => IsLaidOut(presenterOf()?.Child);

        if (page is OverlayGateViewModel gate && await RunOverlayGateAsync(topLevel, gate) is { } problem)
        {
            return problem;
        }

        var laidOut = await WaitUntilAsync(isLaidOut);
        if (presenterOf() is { } presenter && presenter.FindDataTemplate(page) is null)
        {
            return $"no view template matches {page.GetType().Name}";
        }

        if (!laidOut)
        {
            return "its view was not laid out";
        }

        await Task.Delay(s_stay);
        if (page.LoadError is { } error)
        {
            return $"load error: {error}";
        }

        if (page is SignalGateViewModel signals && signals.StartupCheck.Contains("Dispatcher: not checked", StringComparison.Ordinal))
        {
            return OneLine(signals.StartupCheck);
        }

        if (_signalGateRecordPlanted
            && page is SignalGateViewModel gated
            && !(gated.Status.Contains("earlier launch", StringComparison.Ordinal) && gated.Result.Length > 0))
        {
            return $"it does not show the planted record: {OneLine(gated.Status)}";
        }

        // The developer menu shows a page that could not be made as a page with this result.
        return page is DeveloperToolViewModel tool && tool.Result.StartsWith("FAIL:", StringComparison.Ordinal)
            ? OneLine(tool.Result)
            : null;
    }

    private static bool IsLaidOut(Control? view) =>
        view is { IsMeasureValid: true, IsArrangeValid: true, IsEffectivelyVisible: true, Bounds: { Width: > 0, Height: > 0 } };

    // The overlay gate's view starts its run when it attaches, which hides the shell and shows the
    // overlay. The run is good when the overlay is laid out and still runs after the stay; it ends
    // with its own Done button, as a tester ends it, so that the shell is back for the next page.
    private static async Task<string?> RunOverlayGateAsync(TopLevel topLevel, OverlayGateViewModel gate)
    {
        OverlayGateView? overlayOf() => topLevel.GetVisualDescendants().OfType<OverlayGateView>().FirstOrDefault();

        if (!await WaitUntilAsync(() => IsLaidOut(overlayOf())))
        {
            return $"its overlay was not laid out: {OneLine(gate.Status)}";
        }

        await Task.Delay(s_stay);
        if (!gate.Status.StartsWith("Running", StringComparison.Ordinal))
        {
            return $"its run did not go on: {OneLine(gate.Status)}";
        }

        var done = overlayOf()?.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => button.Content is "Done");
        if (done is null)
        {
            return "its overlay has no Done button";
        }

        done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        return await WaitUntilAsync(() => overlayOf() is null) ? null : "Done did not close its overlay";
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> condition)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.Elapsed > s_stepLimit)
            {
                return false;
            }

            await Task.Delay(s_pollInterval);
        }

        return true;
    }

    // ExceptionReport's text on one line, so that each page has one line.
    private static string Describe(Exception exception) => OneLine(ExceptionReport.Describe(exception));

    private static string OneLine(string text) => text.ReplaceLineEndings(" ");

    // To the file first, whose line the app's end cannot take back once the call has returned, then to
    // standard output.
    private void Print(string line)
    {
        var text = $"page-walk: {line}";
        AppendToLinesFile(text);
        _write(text);
    }

    // One write(2) of the whole line to the file, opened with O_APPEND. The walk makes the file, empty,
    // at its first line, so the runner reads a missing file as a walk that wrote nothing. A failure
    // ends the file's lines and is printed, and the runner then fails the walk for the missing lines.
    private void AppendToLinesFile(string text)
    {
        if (_linesFileFailed)
        {
            return;
        }

        try
        {
            if (_linesFile < 0)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_linesPath)!);
                File.Create(_linesPath).Dispose();
                _linesFile = LinesFile.Open(_linesPath);
            }

            LinesFile.Write(_linesFile, Encoding.UTF8.GetBytes(text + "\n"));
        }
        catch (Exception exception)
        {
            _linesFileFailed = true;
            var problem = OneLine($"{exception.GetType().Name}: {exception.Message}");
            _log.Write(LogLevel.Warning, nameof(PageWalk), $"Writing the walk's lines to {LinesFileName} failed with {problem}");
            _write($"page-walk: the walk's lines could not be written to {LinesFileName}: {problem}");
        }
    }

    // The two calls of the C library that the file needs. The file stays open for the life of the app,
    // as standard output does.
    private static class LinesFile
    {
        // The values of Darwin's fcntl.h and errno.h.
        private const int WriteOnly = 0x0001;
        private const int Append = 0x0008;
        private const int CloseOnExec = 0x0100_0000;
        private const int Interrupted = 4;

        private const string Library = "/usr/lib/libc.dylib";

        public static int Open(string path)
        {
            var descriptor = OpenFile(Encoding.UTF8.GetBytes(path + "\0"), WriteOnly | Append | CloseOnExec);
            return descriptor >= 0
                ? descriptor
                : throw new IOException($"open failed with errno {Marshal.GetLastPInvokeError()}.");
        }

        public static void Write(int descriptor, byte[] bytes)
        {
            nint written;
            do
            {
                written = WriteFile(descriptor, bytes, bytes.Length);
            }
            while (written < 0 && Marshal.GetLastPInvokeError() == Interrupted);

            if (written != bytes.Length)
            {
                throw new IOException(written < 0
                    ? $"write failed with errno {Marshal.GetLastPInvokeError()}."
                    : $"write wrote {written} of {bytes.Length} bytes.");
            }
        }

        // int open(const char *path, int oflag, ...): without O_CREAT it reads no mode, so the call
        // passes none, and the variadic part, which Apple's arm64 passes on the stack, stays empty.
        [DllImport(Library, EntryPoint = "open", SetLastError = true)]
        private static extern int OpenFile(byte[] path, int flags);

        // ssize_t write(int fildes, const void *buf, size_t nbyte)
        [DllImport(Library, EntryPoint = "write", SetLastError = true)]
        private static extern nint WriteFile(int descriptor, byte[] buffer, nint count);
    }
}
