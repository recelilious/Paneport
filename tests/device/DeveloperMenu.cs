// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Foundation;
using Paneport.Core;
using Paneport.Core.Dock;
using Paneport.Core.Gates;
using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;
using Paneport.Core.ViewModels;
using Paneport.DeviceTest;
using Paneport.DeviceTest.NativePages;
using Paneport.Steam;
using UIKit;

namespace Paneport.IOS;

// The device test flavor's part of the composition root: the Developer section with its menu,
// whose pages later stages extend (plan section 7.3). The main app compiles the same composition
// root without this file, so it has no Developer section.
internal static partial class CompositionRoot
{
    // Where the gate page says the saved sign-in is kept: M1.3's keychain token store.
    private const string SteamTokenKept = "in the keychain";

    // The Previous run page reads the log file for why the last run ended.
    static partial void AskToLogCapturedLines(ref bool logCaptured) => logCaptured = true;

    static partial void AddDeveloperMenu(DeveloperContext context, ref Func<INavigator, PageViewModel>? developerPage)
    {
        var services = context.Services;
        var log = services.Log;

        // What the gate pages copy and keep goes through the redactor, with what only the app can name.
        var redactor = CreateRedactor();
        var signalGateRecords = new SignalGateRecordStore(context.CachesFolder, new PhysicalFileSystem(), log, redactor);
        if (Application.Current is { } application)
        {
            DeveloperViews.Register(application);
            PageWalk.StartIfAsked(application, context.CachesFolder, signalGateRecords, log);
        }

        NativePageShow.Remember(services, context.CachesFolder);

        var keychain = new KeychainItemStore();

        // One suite object for the life of the app: the plan that Prepare chose stays for the Run that follows.
        var layoutSuite = new JitLayoutSuite(context.CachesFolder, services.Diagnostics.Build.Commit, redactor);

        // One signal gate page for the life of the app: a run outlives the page that started it,
        // so the page opened next shows that run, its Stop and its verdict, instead of a new page
        // that cannot reach it (signals.md section 9).
        var signalGate = new SignalGateViewModel(services.Diagnostics, signalGateRecords, redactor, log);

        // The gate page uses the app's one Steam service, so that there is never a second client with the
        // same login. Only when its creation failed at launch does the page make its own, on its first
        // opening, and then follows the app's returns to the foreground itself. One page for the life of
        // the app keeps its results and its summary when the tester looks elsewhere.
        var steam = new Lazy<SteamServices>(() =>
        {
            if (context.Steam is { } shared)
            {
                return shared;
            }

            var created = CreateSteamServices(log, services.Tokens, context.DownloadsFolder);
            context.Lifecycle.EnteredForeground += (_, _) => created.Service.NotifyForegroundReturned();
            return created;
        });
        var steamGate = new Lazy<SteamGateViewModel>(() => new SteamGateViewModel(
            steam.Value.Service,
            steam.Value.Gate,
            SteamTokenKept,
            services.Diagnostics.Build,
            services.Diagnostics.Device,
            services.Diagnostics.Memory,
            redactor,
            new AvaloniaUiDispatcher(),
            log,
            context.ResumedAtStart,
            services.SteamLibrary is { } library ? library.Library.SignOutAsync : null));

        // The time since the detach and the watch over the process's memory (S5.0.1), made at launch
        // like the console, so that they see JIT come and the app go to the background.
        var dispatcher = new AvaloniaUiDispatcher();
        var detach = new DetachClock(services.Jit, TimeProvider.System);
        var watch = new RunWatch(
            new RegionScanner(), services.Jit, detach, services.Host, services.Diagnostics.Memory, TimeProvider.System, dispatcher, log);
        NoteBackgroundTrips(watch);

        // One memory page for the life of the app: its run goes on while a game shows (memory.md section 11).
        // Its hold on the screen is one of several (ScreenAwake), so its end leaves a game's or a copy's alone.
        IDisposable? memoryAwake = null;
        var memory = new MemoryViewModel(
            new MemoryRunDevice(services.Host, context.CachesFolder),
            new MemoryRecordFile(Path.Combine(context.CachesFolder, MemoryRecordFile.FileName)),
            services.Diagnostics.Build.Commit,
            TimeProvider.System,
            new AvaloniaUiDispatcher(),
            path => new DeviceFileShare(() => AppDelegate.Composition?.Screen).ShareAsync(path),
            on =>
            {
                memoryAwake?.Dispose();
                memoryAwake = on ? ScreenAwake.Shared.Hold() : null;
            },
            () => watch.IsRunning,
            log);
        context.Lifecycle.EnteredBackground += (_, _) => memory.EnteredBackground();
        context.Lifecycle.EnteredForeground += (_, _) => memory.EnteredForeground();

        // One console for the life of the app, made at launch: it follows the host's lines from the start,
        // and its output and summary stay when the tester looks elsewhere (S4.0.3). A program that draws
        // runs on the console's game screen, and the export reads the console, so both reach it lazily.
        var lateNavigator = new LateNavigator();
        Func<RootViewController?> screen = () => AppDelegate.Composition?.Screen;
        var evidence = new EvidenceStore(context.CachesFolder, log);
        var blockCache = new BlockCacheSwitch(context.PrefixFolder);
        ConsoleViewModel? console = null;
        var consoleScreen = new ConsoleScreen(screen, () => new RunStatusViewModel(watch, console!), context.Input, log);
        consoleScreen.Failed += (_, text) => watch.NoteMoment(text);
        consoleScreen.OffMainLayoutsCounted += (_, text) => console!.AddNote(text);
        console = new ConsoleViewModel(
            new GuestSession(
                NSBundle.MainBundle.BundlePath,
                context.PrefixFolder,
                Path.Combine(context.CachesFolder, "shaders"),
                blockCache,
                context.PrefixInstall,
                context.Audio),
            services,
            lateNavigator,
            TimeProvider.System,
            dispatcher,
            consoleScreen,
            detach,
            () => ExportAsync(services, redactor, evidence, new DeviceFileShare(screen), console!, watch, detach),
            services.Games?.Controller.LaunchSession);

        // A program that shows nothing can run for minutes too, in which nobody touches the screen.
        IDisposable? consoleAwake = null;
        console.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(ConsoleViewModel.IsSessionRunning))
            {
                consoleAwake?.Dispose();
                consoleAwake = console.IsSessionRunning ? ScreenAwake.Shared.Hold() : null;
            }
        };
        watch.RunSummarized += (_, lines) =>
        {
            foreach (var line in lines)
            {
                console.AddNote(line);
            }
        };

        // One try for the life of the app, made when its page first opens. What a second or third
        // round left that did not come to its end is deleted now, whether or not somebody opens the
        // page.
        var shaders = Path.Combine(context.CachesFolder, "shaders");
        var secondRound = new DockRoundPrefix(context.Prefixes, shaders, log);
        var thirdRound = new DockRoundPrefix(context.Prefixes, shaders, log, DockRoundPrefix.ThirdName);
        _ = secondRound.DeleteAsync();
        _ = thirdRound.DeleteAsync();

        // The device's names are asked for here, on the main thread, as for the redactor. The names of files
        // on this page and on the next one are masked with them.
        string[] deviceNames = [UIDevice.CurrentDevice.Name, Environment.MachineName];
        var dockTry = new Lazy<DockTryViewModel>(
            () => new DockTryViewModel(ComposeDockTry(context, secondRound, thirdRound, dispatcher, redactor, deviceNames), log));

        // One page of the prefix's files for the life of the app: armed, it follows a session from behind
        // the game's screen. Its texts lie beside the diagnostics exports' folder, so that neither pushes
        // the other's files out.
        var prefixFiles = new Lazy<PrefixFilesViewModel>(() => new PrefixFilesViewModel(
            services.Games?.Controller,
            new PrefixFileLister(TimeProvider.System),
            Path.GetDirectoryName(context.PrefixFolder)!,
            redactor,
            deviceNames,
            context.Tokens.ReadAccountNameAsync,
            new EvidenceStore(Path.Combine(context.CachesFolder, "prefix-files"), log),
            new DeviceFileShare(screen).ShareAsync,
            services.Diagnostics.Build.Commit,
            TimeProvider.System,
            log));

        // One probe for the life of the app, so that a second page finds a run that is still going.
        var vulkanProbe = new VulkanProbe(
            context.CachesFolder,
            NSBundle.MainBundle.BundlePath,
            services.Diagnostics.Build.Commit,
            services.Diagnostics.Device,
            redactor,
            new DeviceFileShare(screen).ShareAsync);

        developerPage = navigator =>
        {
            lateNavigator.Pages = navigator;
            return new DeveloperMenuViewModel(
                navigator,
                [
                    new DeveloperEntry(
                        "Console",
                        "Runs a Windows test program in the launch's one session, shows its output or its picture, and exports the run's diagnostics, for L4 and L5.",
                        () => console),
                    new DeveloperEntry(
                        "Block cache",
                        "Keeps the code that FEX translated for the console's next session, to measure what a second start saves (L6). Off at each launch of the app. Not yet verified on device.",
                        () => blockCache.CreatePage(log)),
                    new DeveloperEntry(
                        "Interface conformance",
                        "Compares every struct of the host interface between the host and Paneport.Interop (C-0005 section 5).",
                        () => DeveloperTools.InterfaceConformance(log)),
                    new DeveloperEntry(
                        "Token store",
                        "Writes, reads and deletes a test item in the keychain, under a key that is never the sign-in's.",
                        () => DeveloperTools.TokenStore(keychain, log)),
                    new DeveloperEntry(
                        "Crash record",
                        "Writes a crash record marked as a test, which Diagnostics shows after the next launch.",
                        () => DeveloperTools.CrashRecord(log)),
                    new DeveloperEntry(
                        "Previous run",
                        "Shows the crash record's message and the last 40 lines of the previous run's log (L4).",
                        () => DeveloperTools.PreviousRun(context.CachesFolder, Path.Combine(context.CachesFolder, LogsFolderName), redactor, log)),
                    new DeveloperEntry(
                        "Exception probes",
                        "Throws an exception that nothing catches in one place at a time, which ends the app, so that Diagnostics shows the managed exception record after the next launch (M2.4).",
                        () => new ExceptionProbesViewModel(log)),
                    new DeveloperEntry(
                        "JIT setup",
                        "Opens the main app's JIT setup screen, which the Settings page opens too.",
                        () => new JitSetupViewModel(services.Jit, services.Diagnostics.Device, services.Diagnostics.Memory, log)),
                    new DeveloperEntry(
                        "JIT pool layout",
                        "Runs the layout probes P1 to P3 on the JIT code pool and logs the address map, for the L4 evidence.",
                        () => DeveloperTools.JitLayout(services.Host, log)),
                    new DeveloperEntry(
                        "JIT layout suite",
                        "Runs the L4 layout suite on the JIT code pool: prepare a pool plan before JIT is enabled, then run the probes of launch 2 or 3 and keep their results in a file.",
                        () => layoutSuite.CreatePage(log)),
                    new DeveloperEntry(
                        "JIT self-test",
                        "Runs a routine of the host's own from the first page of each region of the JIT code pool, once JIT is enabled.",
                        () => DeveloperTools.JitSelfTest(log)),
                    new DeveloperEntry(
                        "Memory",
                        "Shows the memory limit, footprint, peak, Game Mode flag and thermal state, runs the memory tier's canary of 512 MiB, and measures how iOS answers when memory runs out; three of its runs close the app on purpose (memory.md sections 9 and 11). Not yet verified on device.",
                        () => memory),
                    new DeveloperEntry(
                        "Input",
                        "Shows what the host received of controllers, keyboard and mouse: the state of each gamepad slot, and the last 12 events with the count of dropped ones. Not yet verified on device.",
                        () => new InputViewModel(context.Input, log)),
                    new DeveloperEntry(
                        "Input check",
                        "Opens the main app's Input check page, which the Settings page opens too.",
                        () => new InputCheckViewModel(services.InputCheck!, log)),
                    new DeveloperEntry(
                        "Signal gate",
                        "Runs the signal dispatcher's stress test for four hours, or for ten minutes, and gives the verdict of L2 step 13.",
                        () => signalGate),
                    new DeveloperEntry(
                        "Steam gate",
                        "Signs in to Steam by approval, by code or by QR code, then reads licenses and app information, gets a depot key and a manifest request code, and downloads a manifest and verified chunks (L2 steps 16 to 28).",
                        () => steamGate.Value),
                    new DeveloperEntry(
                        "Dock first try",
                        "Loads Valve's client library once, without a sign-in, and shows what happened for the evidence record (M8.2). It offers nothing while this build has no candidate.",
                        () => dockTry.Value),
                    new DeveloperEntry(
                        "Prefix files",
                        "Lists which files lie in a prefix while a game's session runs and after its cleanup, by place and name only, for step 8 of the L8 gate.",
                        () => prefixFiles.Value),
                    new DeveloperEntry(
                        "Overlay gate",
                        "Shows a moving test pattern with an Avalonia overlay over it, for the blend, touch and frame-rate checks of L2 steps 3 to 10.",
                        () => new OverlayGateViewModel(services.Diagnostics, redactor, log)),
                    new DeveloperEntry(
                        "Vulkan probe",
                        "Checks off screen whether the KosmicKrisp driver runs on this phone, and gives a verdict. Not yet verified on device.",
                        () => vulkanProbe.CreatePage(log)),
                ],
                log,
                () => ReadBuildAndDevice(services, redactor, log));
        };
    }

    // The first try of Valve's client library (docs/design/dock-host.md section 10). It shares the
    // launch flow's Dock host folder, token channel and sign-off, and asks the launch flow whether
    // a game has the session.
    private static DockTry ComposeDockTry(
        DeveloperContext context,
        DockRoundPrefix secondRound,
        DockRoundPrefix thirdRound,
        AvaloniaUiDispatcher dispatcher,
        PersonalDataRedactor redactor,
        IReadOnlyList<string> deviceNames)
    {
        var services = context.Services;
        var controller = services.Games?.Controller ?? throw new InvalidOperationException("This build has no launch flow.");
        var dock = controller.Dock ?? throw new InvalidOperationException("This build has no Dock path.");
        var candidate = DockTryBuild.Candidate(ClientPins.LoadShipped().TableOrEmpty.UpdateServer);
        var dockTry = new DockTry(
            candidate,
            new DockTryParts
            {
                Host = services.Host,
                Jit = services.Jit,
                Prefixes = context.Prefixes,
                Session = new DeviceGameSession(NSBundle.MainBundle.BundlePath, context.Audio),
                ValveCache = services.ValveCache,
                Tokens = dock.Tokens,
                SignIns = context.Tokens,
                Unpacker = new DockTryUnpacker(new ClientInstaller(
                    candidate?.Table ?? ClientPinTable.Empty, context.ContainerRoot, new BackupMarks(), services.Log)),

                // As for the app's own download: the default handler of .NET for iOS cannot be used.
                PackageSource = new HttpClientPackageSource(new HttpClient(new SocketsHttpHandler())),
                PackageFiles = new PhysicalClientPackageFiles(),
                ContainerRoot = context.ContainerRoot,
                HostFolder = dock.HostFolder,
                ShaderCacheRoot = Path.Combine(context.CachesFolder, "shaders"),
                Arguments = DockTryBuild.Arguments,
                SecondRoundArguments = DockTryBuild.SecondRoundArguments,
                SecondRoundPrefix = secondRound,
                ThirdRoundStep = DockTryBuild.ThirdRoundStep,
                ThirdRoundArguments = DockTryBuild.ThirdRoundArguments,
                ThirdRoundPrefix = thirdRound,
                Handoff = dock.Handoff,
                Steam = context.Steam?.Service,
                KnownApp = context.Steam?.KnownApp,
                Redactor = redactor,
                DeviceNames = deviceNames,
                LaunchSession = controller.LaunchSession,
                Dispatcher = dispatcher,
                Time = TimeProvider.System,
                Log = services.Log,
            });

        // A try takes minutes in which nobody touches the screen. Without a hold on it iOS would lock the phone
        // meanwhile, and put the app aside with the session that it runs.
        IDisposable? awake = null;
        dockTry.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(DockTry.IsRunning))
            {
                awake?.Dispose();
                awake = dockTry.IsRunning ? ScreenAwake.Shared.Hold() : null;
            }
        };
        return dockTry;
    }

    // The menu's read of the build and the device, in two steps that a walk marks in its file (WalkTrace):
    // a walk got stuck here once, and the lines say which step the UI thread was in.
    private static string ReadBuildAndDevice(AppServices services, PersonalDataRedactor redactor, ILog log)
    {
        var diagnostics = WalkTrace.Step(
            "menu: reading the build and the device",
            () => new DiagnosticsViewModel(services.Host, services.Diagnostics, log));
        return WalkTrace.Step("menu: making and redacting the text", () => BuildAndDeviceText.Of(diagnostics, redactor));
    }

    // Tells the watch about the app's trips to the background, each of which it scans after. UIKit says
    // that the scene enters the foreground at launch too, which is no return. The observers stay for the
    // life of the app.
    private static void NoteBackgroundTrips(RunWatch watch)
    {
        var away = false;
        _ = NSNotificationCenter.DefaultCenter.AddObserver(UIScene.DidEnterBackgroundNotification, _ =>
        {
            away = true;
            watch.NoteLifecycle("entered the background");
        });
        _ = NSNotificationCenter.DefaultCenter.AddObserver(UIScene.WillEnterForegroundNotification, _ =>
        {
            if (away)
            {
                away = false;
                watch.NoteLifecycle("returned to the foreground");
            }
        });
    }

    // The diagnostics export (S5.0.2): reads everything on the main thread, writes the redacted text to
    // the caches folder and offers the file in the share sheet. Returns the sentence for the console.
    private static async Task<string> ExportAsync(
        AppServices services,
        PersonalDataRedactor redactor,
        EvidenceStore store,
        DeviceFileShare share,
        ConsoleViewModel console,
        RunWatch watch,
        DetachClock detach)
    {
        var diagnostics = new DiagnosticsViewModel(services.Host, services.Diagnostics, services.Log);
        var evidence = new RunEvidence
        {
            MadeAt = TimeProvider.System.GetUtcNow(),
            Build = diagnostics.BuildRows,
            Device = diagnostics.DeviceRows,
            Entitlements = diagnostics.EntitlementRows,
            Host =
            [
                new("Implementation", diagnostics.HostName),
                new("Interface version", diagnostics.AbiVersion),
                new("Compatibility", diagnostics.AbiCompatibility),
                new("Import", diagnostics.HostImport),
            ],
            Jit = services.Jit.Status,
            JitTimeline = services.Jit.Timeline,
            DetachedAt = detach.DetachedAt,
            Summary = console.SummaryRows,
            Scans = watch.Scans,
            Moments = watch.Moments,
            Memory = watch.MemorySamples,
            PeakMemory = watch.PeakMemory,
            HighestThermal = watch.HighestThermal,
            Console = console.KeptLines,
            ConsoleLinesRemoved = console.RemovedLines,
            Folders = [(ContainerFolders.FindRoot(), "container"), (NSBundle.MainBundle.BundlePath, "bundle")],
        };
        var path = await store.WriteAsync(EvidenceReport.Build(evidence, redactor), evidence.MadeAt, CancellationToken.None);
        await share.ShareAsync(path);
        return $"Exported {Path.GetFileName(path)}.";
    }
}
