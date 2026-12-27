// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Text;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.iOS;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using CoreFoundation;
using Foundation;
using Microsoft.Win32.SafeHandles;
using Paneport.Core.Gates;
using Paneport.Core.Logging;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest;

// The simulator walk of C-0011 section 4: over the app's own services, it opens the first start, every
// tab, every page that a row of the settings leads to, and every page of the developer menu, waits until
// each one is on the screen and laid out, and reports what went wrong. It runs only when the launch
// asks for it with the argument --page-walk, which no launch from the home screen can pass, and the
// ios job asks for it in the iOS simulator (eng/mac/walk-pages.sh). Pages of gates are opened, not
// started, except the Overlay gate's, which opening starts on a device too. What needs a game or an
// account is in the walks over invented titles (NativePages/NativePageWalk.cs). A page is announced
// before it opens, so that the last line names the page that ended the app. Each line goes to a file,
// from which eng/mac/walk-pages.sh takes its verdict, while it can be written, and to standard output.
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

    // More than the settings ask for before they offer the developer mode.
    private const int MostTaps = 10;

    // A page's load, and then its layout, may each take this long. It is generous, because a busy
    // runner is slow after the first boot of a new simulated iPhone. eng/mac/walk-pages.sh has the
    // outer limit, which also ends a walk whose UI thread is blocked.
    private static readonly TimeSpan s_stepLimit = TimeSpan.FromSeconds(60);

    // A page takes about half a second to go back.
    private static readonly TimeSpan s_backStillGoes = TimeSpan.FromMilliseconds(100);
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

    // Starts the walk with the app's first turn when the launch asks for one; otherwise does nothing.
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

        DispatchQueue.MainQueue.DispatchAsync(() => _ = walk.RunAsync());
    }

    private async Task RunAsync()
    {
        try
        {
            // The head shows the frame once its screen is there, and the shelf then loads.
            if (!await WaitUntilAsync(() => FrameShows() && Frame.Shelf is { IsLoading: false } shelf
                && (shelf.Groups.Count > 0 || shelf.Empty is not null || shelf.LoadError is not null)))
            {
                throw new TimeoutException("The first page did not show.");
            }

            // Nothing is on a new simulated iPhone, so the first start covers the shelf, once the Steam service has
            // said that no sign-in is kept. No launch before the walk ends it.
            if (Frame.Shelf.Empty is not null && !await WaitUntilAsync(() => Frame.FirstStart is not null))
            {
                throw new TimeoutException("The first start did not show over an empty shelf.");
            }

            if (NSProcessInfo.ProcessInfo.Arguments
                .FirstOrDefault(argument => argument.StartsWith("--trial=", StringComparison.Ordinal)) is { } trial)
            {
                await TryTheFirstStartAsync(trial["--trial=".Length..]);
                Print("done: trial");
                return;
            }

            RunHostedLayerCheck();
            CheckTheGamesScreen();
            if (_plant is not null)
            {
                var pages = Frame.FirstStart ?? Frame.SelectedPages;
                var planted = PlantedPageViewModel.Create(_plant, pages, _log);
                await VisitAsync(pages, planted.Header, () => pages.PushAsync(planted, CancellationToken.None));
                if (pages.Top is DeveloperMenuViewModel menu)
                {
                    await VisitEntriesAsync(pages, menu);
                }
            }
            else
            {
                await VisitTheFirstStartAsync();
                foreach (var tab in Frame.Tabs)
                {
                    await VisitTabAsync(tab);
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

    private static RootViewController Screen =>
        AppDelegate.Composition?.Screen ?? throw new InvalidOperationException("There is no screen.");

    private static FrameViewModel Frame =>
        AppDelegate.Composition?.Frame ?? throw new InvalidOperationException("The app did not start.");

    private static FrameController? Shown => Screen.PresentedViewController as FrameController;

    private static bool FrameShows() =>
        AppDelegate.Composition?.Screen is not null
        && Shown is { IsBeingPresented: false, IsBeingDismissed: false, ViewIfLoaded.Window: not null };

    // The frame lies over the game's screen, which has to stay in the window for the pages and a start to ask it.
    private void CheckTheGamesScreen()
    {
        if (!(GameDisplay.RefreshRateOf(Screen) > 0 && GameDisplay.PixelsOf(Screen).IsKnown))
        {
            _failed++;
            Print("FAIL the game's screen: it has no refresh rate or no size under the pages");
        }
    }

    // Only on test/native-shelf: the walk's steps over the first start, as they are or without the check of the
    // hosted layer, with all that happened to the covers.
    private async Task TryTheFirstStartAsync(string trial)
    {
        static string state() => Shown?.PresentedViewController is { } cover
            ? $"{cover.GetType().Name} comes {cover.IsBeingPresented}, goes {cover.IsBeingDismissed}, moves {cover.GetTransitionCoordinator() is not null}, "
                + $"window {cover.ViewIfLoaded?.Window is not null}, over it {cover.PresentedViewController?.GetType().Name ?? "nothing"}"
            : "no cover";

        CoverTrace.Say($"walk: the first start is wanted; {state()}");
        if (trial == "as-is")
        {
            RunHostedLayerCheck();
            CheckTheGamesScreen();
            CoverTrace.Say($"walk: after the hosted layer; {state()}");
        }

        var pages = Frame.FirstStart!;
        var start = (FirstStartViewModel)pages.Top;
        CoverTrace.Say($"walk: it shows {await WaitUntilAsync(() => WhatIsMissing(pages) is null)}; {state()}");
        await Task.Delay(s_stay);
        await ExecuteAsync(start.MainButton.Command);
        CoverTrace.Say($"walk: the sign-in shows {await WaitUntilAsync(() => WhatIsMissing(pages) is null)}; {state()}");
        await Task.Delay(s_stay);
        pages.GoBackFrom(pages.Top);
        CoverTrace.Say($"walk: it is back {await WaitUntilAsync(() => WhatIsMissing(pages) is null)}; {state()}");
        await ExecuteAsync(start.Later.Command);
        CoverTrace.Say($"walk: not now, wanted {Frame.FirstStart is not null}; {state()}");
        var clock = Stopwatch.StartNew();
        while (Shown?.PresentedViewController is not null && clock.Elapsed < TimeSpan.FromSeconds(8))
        {
            await Task.Delay(s_pollInterval);
        }

        var stays = Shown?.PresentedViewController is not null;
        Print($"trial {trial} {(CoverTrace.Old ? "old" : "new")}: {(stays ? "STAYS" : "gone")} after {clock.ElapsedMilliseconds} ms; {state()}");
        foreach (var line in CoverTrace.Lines)
        {
            Print("    " + line);
        }
    }

    // The first start leads to the sign-in with its first button, and "Not now" ends it.
    private async Task VisitTheFirstStartAsync()
    {
        if (Frame.FirstStart is not { } pages)
        {
            return;
        }

        var start = (FirstStartViewModel)pages.Top;
        await VisitAsync(pages, start.Header, () => Task.CompletedTask, isOpen: true);
        await VisitAsync(pages, $"{start.Header} > {start.MainButton.Text}", () => ExecuteAsync(start.MainButton.Command));

        // A quick player taps "Not now" while the sign-in still goes back, and the first start has to go then too.
        Print("leaving the first start while the sign-in goes back");
        pages.GoBackFrom(pages.Top);
        await Task.Delay(s_backStillGoes);
        await ExecuteAsync(start.Later.Command);
        if (!await WaitUntilAsync(() => Shown?.PresentedViewController is null))
        {
            throw new TimeoutException("The first start did not go.");
        }
    }

    private async Task VisitTabAsync(FrameTab tab)
    {
        await VisitAsync(tab.Pages, tab.Title, () => Frame.SelectAsync(tab.Kind), isOpen: true);
        if (tab.Pages.Top is SettingsPageViewModel settings)
        {
            await TurnOnTheDeveloperModeAsync(settings);
            await VisitRowsAsync(tab.Pages, settings, tab.Title);
        }
    }

    // As a player does: taps on the version, and a yes to the question.
    private static async Task TurnOnTheDeveloperModeAsync(SettingsPageViewModel settings)
    {
        var version = settings.Groups.SelectMany(group => group.Rows).OfType<PlainRowViewModel>()
            .First(row => row.Name == SettingsTexts.Version);
        for (var taps = 0; taps < MostTaps && settings.Question is null; taps++)
        {
            await ExecuteAsync(version.Command!);
        }

        if (settings.Question is not { } question)
        {
            throw new InvalidOperationException("The settings do not offer the developer mode.");
        }

        await ExecuteAsync(question.Yes);
        if (!await WaitUntilAsync(() => FrameShows() && Shown!.PresentedViewController is null))
        {
            throw new TimeoutException("The question about the developer mode did not go.");
        }
    }

    // The pages behind the rows of a page, one after the other, and what those lead to. Of a list of its own kind,
    // the licenses, the first one stands for all.
    private async Task VisitRowsAsync(PageStack pages, RowsPageViewModel page, string name)
    {
        var rows = page.Groups.SelectMany(group => group.Rows).OfType<PlainRowViewModel>()
            .Where(row => row.Kind == RowKind.Page).ToList();
        foreach (var row in page is LicensesPageViewModel ? rows.Take(1) : rows)
        {
            var rowName = $"{name} > {row.Name}";
            await VisitAsync(pages, rowName, () => ExecuteAsync(row.Command!));
            switch (pages.Top)
            {
                case DeveloperMenuViewModel menu:
                    await VisitEntriesAsync(pages, menu);
                    break;
                case RowsPageViewModel inner when !ReferenceEquals(inner, page):
                    await VisitRowsAsync(pages, inner, rowName);
                    break;
                default:
                    break;
            }

            await GoBackToAsync(pages, page, rowName);
        }
    }

    private async Task VisitEntriesAsync(PageStack pages, DeveloperMenuViewModel menu)
    {
        foreach (var entry in menu.Entries)
        {
            var name = $"{menu.Header} > {entry.Title}";
            await VisitAsync(pages, name, () => menu.OpenCommand.ExecuteAsync(entry));
            var isSignalGate = pages.Top is SignalGateViewModel;
            await GoBackToAsync(pages, menu, name);
            if (isSignalGate)
            {
                await VisitWithRecordAsync(pages, name, () => menu.OpenCommand.ExecuteAsync(entry));
                await GoBackToAsync(pages, menu, name);
            }
        }
    }

    private static Task ExecuteAsync(ICommand command)
    {
        if (command is IAsyncRelayCommand waits)
        {
            return waits.ExecuteAsync(null);
        }

        command.Execute(null);
        return Task.CompletedTask;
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

    // Opens one page and prints its result. isOpen is for a page that is the first one of its stack.
    private async Task VisitAsync(PageStack pages, string name, Func<Task> open, bool isOpen = false)
    {
        var before = isOpen ? null : pages.Top;
        _pages++;
        Print($"opening {name}");
        string? failure;
        try
        {
            await open().WaitAsync(s_stepLimit);
            failure = ReferenceEquals(pages.Top, before) ? "the page did not open" : await InspectAsync(pages);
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
    }

    // Goes back to a page, with a line before and one after: the walk of PR #143 stopped here, in the
    // UI thread, and nothing said where. The lines start with "back", so that walk-pages.sh takes them
    // for neither a page that opens, nor a result, nor the final line.
    private async Task GoBackToAsync(PageStack pages, PageViewModel page, string origin)
    {
        Print($"back from {origin}");
        var clock = Stopwatch.StartNew();
        while (!ReferenceEquals(pages.Top, page) && pages.Pages.Count > 1)
        {
            pages.GoBackFrom(pages.Top);
        }

        var shows = await WaitUntilAsync(() => WhatIsMissing(pages) is null);
        Print($"back at {page.Header} after {clock.ElapsedMilliseconds} ms");
        if (!shows)
        {
            throw new TimeoutException($"{page.Header} did not come back.");
        }
    }

    // Opens the signal gate page a second time, with a planted record of a run that did not end, and takes
    // the record away again. A record that is already there, as in a simulator of a developer, is kept:
    // the first visit then showed it.
    private async Task VisitWithRecordAsync(PageStack pages, string name, Func<Task> open)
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
            await VisitAsync(pages, $"{name}, with a record", open);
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

    // What is wrong with an open page, or null. A page of Avalonia's without a view template gets the
    // fallback, its type's name as text, and a view whose template throws inside a binding leaves the page
    // blank with a warning in the log (ViewTemplates), so neither ends the app.
    private async Task<string?> InspectAsync(PageStack pages)
    {
        var page = pages.Top;
        if (page is OverlayGateViewModel gate && await RunOverlayGateAsync(gate) is { } problem)
        {
            return problem;
        }

        var shows = await WaitUntilAsync(() => WhatIsMissing(pages) is null);
        if (PresenterOf(pages) is { } presenter && presenter.FindDataTemplate(page) is null)
        {
            return $"no view template matches {page.GetType().Name}";
        }

        if (!shows)
        {
            return WhatIsMissing(pages) ?? "it came too late";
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

    // What the page on top of a stack still lacks on the screen, or null. The first start's stack lies over the frame.
    private static string? WhatIsMissing(PageStack pages)
    {
        if (!FrameShows())
        {
            return "the pages do not show";
        }

        var navigation = NavigationOf(pages);
        if (navigation is not { TopViewController: { ViewIfLoaded: { Window: not null } view } controller }
            || navigation.ViewControllers?.Length != pages.Pages.Count
            || navigation.GetTransitionCoordinator() is not null)
        {
            return "its controller does not show";
        }

        return view.Bounds.Width <= 0 || view.Bounds.Height <= 0 ? "its view has no size"
            : controller is HostedPageController && !IsLaidOut(PresenterOf(pages)?.Child) ? "its view was not laid out"
            : null;
    }

    // The controller of a stack of pages, or null while something else shows: UIKit hears of another tab a turn later.
    private static UINavigationController? NavigationOf(PageStack pages) =>
        ReferenceEquals(pages, Frame.FirstStart) ? Shown?.PresentedViewController as UINavigationController
        : Shown is { SelectedTab: { } tab } shown
            && ReferenceEquals(pages, Frame.Tabs[Array.FindIndex(shown.Tabs, made => made.Equals(tab))].Pages)
            ? tab.ViewController as UINavigationController
        : null;

    // Where Avalonia draws the page on top of a stack; null for a page of iOS's controls, and before it is drawn.
    private static ContentPresenter? PresenterOf(PageStack pages) =>
        NavigationOf(pages)?.TopViewController is HostedPageController hosted
            ? hosted.ViewIfLoaded?.Subviews.OfType<AvaloniaView>().SingleOrDefault()?.Content is Control drawn
                ? drawn.GetVisualDescendants().OfType<ContentPresenter>()
                    .FirstOrDefault(presenter => ReferenceEquals(presenter.Content, pages.Top))
                : null
            : null;

    private static bool IsLaidOut(Control? view) =>
        view is { IsMeasureValid: true, IsArrangeValid: true, IsEffectivelyVisible: true, Bounds: { Width: > 0, Height: > 0 } };

    // The overlay gate's view starts its run when it attaches, which takes the pages away and shows the
    // overlay. The run is good when the overlay is laid out and still runs after the stay; it ends
    // with its own Done button, as a tester ends it, so that the pages are back for the next one.
    private static async Task<string?> RunOverlayGateAsync(OverlayGateViewModel gate)
    {
        static OverlayGateView? overlay() => Screen.Overlay as OverlayGateView;

        if (!await WaitUntilAsync(() => IsLaidOut(overlay())))
        {
            return $"its overlay was not laid out: {OneLine(gate.Status)}";
        }

        await Task.Delay(s_stay);
        if (!gate.Status.StartsWith("Running", StringComparison.Ordinal))
        {
            return $"its run did not go on: {OneLine(gate.Status)}";
        }

        if (Screen.PresentedViewController is not null)
        {
            return "the pages still cover its overlay";
        }

        var done = overlay()?.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => button.Content is "Done");
        if (done is null)
        {
            return "its overlay has no Done button";
        }

        done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        return await WaitUntilAsync(() => overlay() is null) ? null : "Done did not close its overlay";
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
