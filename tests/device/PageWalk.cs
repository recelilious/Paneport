// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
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
using Paneport.DeviceTest.NativePages;
using Paneport.IOS;
using Paneport.IOS.Pages;
using Paneport.UI.Views;

namespace Paneport.DeviceTest;

// The simulator walk of C-0011 section 4: it opens every page that the shell and the developer menu
// list, waits until each one is laid out, and reports what went wrong. It runs only when the launch
// asks for it with the argument --page-walk, which no launch from the home screen can pass, and the
// ios job asks for it in the iOS simulator (eng/mac/walk-pages.sh). Pages of gates are opened, not
// started, except the Overlay gate's, which opening starts on a device too. The menu's native pages
// are opened over the app, checked and closed again. A page is announced before it opens, so that
// the last line names the page that ended the app. Each line goes to a file, from which
// eng/mac/walk-pages.sh takes its verdict, while it can be written, and to standard output.
// A launch for the walk also runs a heartbeat (WalkHeartbeatThread: walk-heartbeat.txt, a line a second)
// and marks its steps back to the menu and the menu's read of the build and the device in the same
// file, for the next walk that gets stuck (WalkTrace). None of those lines is one that the runner reads
// for its verdict.
// The walk never handles an exception of the dispatcher or of a layout pass: those end the app, as
// they do in a normal launch (C-0010 section 2).
internal sealed class PageWalk
{
    private const string Argument = "--page-walk";
    private const string PlantArgument = "--page-walk-plant=";

    // The developer menu's page whose button opens the native pages.
    private const string NativePagesHeader = "Native pages";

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
    private Action<byte[]>? _appendLine;
    private bool _linesFileFailed;
    private bool _started;
    private bool _signalGateRecordPlanted;
    private bool _openedNativePages;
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

        // The heartbeat and the menu's breadcrumbs: evidence for a walk that gets stuck (walk-pages.sh prints it).
        WalkTrace.SetSink(walk.Print);
        WalkHeartbeatThread.Start(cachesFolder);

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

            RunHostedLayerCheck();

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

                if (!_openedNativePages)
                {
                    throw new InvalidOperationException("The developer menu has no page that opens the native pages.");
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

    // The game view's hosted layer, once, before the pages: a failure counts as a failed page.
    private void RunHostedLayerCheck()
    {
        string? failure;
        try
        {
            failure = AppDelegate.Composition?.Screen is { } screen
                ? HostedLayerCheck.Run(screen, Print)
                : "there is no screen";
        }
        catch (Exception exception)
        {
            failure = Describe(exception);
        }

        if (failure is not null)
        {
            _failed++;
            Print($"FAIL hosted layer: {failure}");
        }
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

        Report(name, failure);
        if (shell.CurrentPage is not DeveloperMenuViewModel menu || ReferenceEquals(menu, before))
        {
            return;
        }

        foreach (var entry in menu.Entries)
        {
            var entryName = $"{name} > {entry.Title}";
            await VisitAsync(shell, topLevel, entryName, () => menu.OpenCommand.ExecuteAsync(entry));
            var isSignalGate = shell.CurrentPage is SignalGateViewModel;
            if (shell.CurrentPage is DeveloperToolViewModel { Header: NativePagesHeader } pages)
            {
                await VisitNativePagesAsync($"{entryName}, opened", pages);
            }

            GoBackTo(shell, menu, entryName, name);
            if (isSignalGate)
            {
                await VisitWithRecordAsync(shell, topLevel, entryName, () => menu.OpenCommand.ExecuteAsync(entry));
                GoBackTo(shell, menu, entryName, name);
            }
        }
    }

    private void Report(string name, string? failure)
    {
        if (failure is null)
        {
            Print($"ok {name}");
        }
        else
        {
            _failed++;
            Print($"FAIL {name}: {failure}");
        }
    }

    // Opens the native pages with the page's button, as a tester does. A game that starts from them shows
    // in the app's own view, so under them that view has to know the screen's refresh rate and size.
    private async Task VisitNativePagesAsync(string name, DeveloperToolViewModel page)
    {
        _openedNativePages = true;
        _pages++;
        Print($"opening {name}");
        if (AppDelegate.Composition?.Screen is not { } screen)
        {
            Report(name, "there is no screen");
            return;
        }

        string? failure;
        try
        {
            await page.RunCommand.ExecuteAsync(page.Actions[0]).WaitAsync(s_stepLimit);
            if (page.Result.StartsWith("FAIL:", StringComparison.Ordinal))
            {
                failure = OneLine(page.Result);
            }
            else if (!await WaitUntilAsync(() => Presenting.Topmost(screen)
                is FrameController { IsBeingPresented: false, ViewIfLoaded.Window: not null }))
            {
                failure = "the native pages did not show";
            }
            else
            {
                // A view that a presentation covers leaves the window only when the presentation has ended.
                await Task.Delay(s_stay);
                var rate = GameDisplay.RefreshRateOf(screen);
                failure = rate > 0 && GameDisplay.PixelsOf(screen).IsKnown
                    ? null
                    : "the app's view under the native pages has no refresh rate or no size";
            }
        }
        catch (Exception exception)
        {
            failure = Describe(exception);
        }

        NativePagesScreen.Close?.Invoke();
        if (!await WaitUntilAsync(() => screen.PresentedViewController is null))
        {
            failure ??= "the native pages did not close";
        }

        Report(name, failure);
    }

    // Goes back to the menu, with a line before and one after: the walk of PR #143 stopped here, in the
    // UI thread, and nothing said where. The lines start with "back", so that walk-pages.sh takes them
    // for neither a page that opens, nor a result, nor the final line.
    private void GoBackTo(ShellViewModel shell, PageViewModel page, string origin, string destination)
    {
        Print($"back from {origin}");
        var clock = Stopwatch.StartNew();
        while (!ReferenceEquals(shell.CurrentPage, page) && shell.CanGoBack)
        {
            shell.GoBackCommand.Execute(null);
        }

        Print($"back at {destination} after {clock.ElapsedMilliseconds} ms");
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

    // To the file first, then to standard output. Once the file's Write has returned, the line is in
    // the kernel, and the app's end cannot take it back.
    private void Print(string line)
    {
        var text = $"page-walk: {line}";
        AppendToLinesFile(text);
        _write(text);
    }

    // The walk makes the file, empty, at its first line, and keeps it open for the life of the app, as
    // it keeps standard output. The stream has no buffer, so each line goes to the kernel in its Write.
    // A failure ends the file's lines: the walk logs it and prints it on standard output, and the runner
    // reports it as the cause and fails the walk. The lines on standard output go on.
    private void AppendToLinesFile(string text)
    {
        if (_linesFileFailed)
        {
            return;
        }

        try
        {
            if (_appendLine is null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_linesPath)!);
                var stream = new FileStream(_linesPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite, bufferSize: 0);
                _appendLine = bytes => stream.Write(bytes);
            }

            _appendLine(Encoding.UTF8.GetBytes(text + "\n"));
        }
        catch (Exception exception)
        {
            _linesFileFailed = true;
            var problem = OneLine($"{exception.GetType().Name}: {exception.Message}");
            _log.Write(LogLevel.Warning, nameof(PageWalk), $"Writing the walk's lines to {LinesFileName} failed with {problem}");
            _write($"page-walk: the walk's lines could not be written to {LinesFileName}: {problem}");
        }
    }
}
