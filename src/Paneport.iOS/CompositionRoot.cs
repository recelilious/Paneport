// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Avalonia;
using Avalonia.Logging;
using Avalonia.Threading;
using Foundation;
using Paneport.Core;
using Paneport.Core.About;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Covers;
using Paneport.Core.Diagnostics;
using Paneport.Core.Dock;
using Paneport.Core.Downloads;
using Paneport.Core.Files;
using Paneport.Core.Heat;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Jit;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Memory;
using Paneport.Core.Prefixes;
using Paneport.Core.Receiving;
using Paneport.Core.Saves;
using Paneport.Core.Security;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Steam;
using Paneport.Core.Storage;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Interop;
using Paneport.IOS.Pages;
using Paneport.Steam;
using Paneport.Steam.Dock;
using Paneport.UI;
using UIKit;

namespace Paneport.IOS;

// Wires the iOS head by hand, at launch, on the main thread (ios-app-head.md section 3): the
// storage folders and the log first, so that every later step can log; the previous run's crash
// records; the recorder of unhandled managed exceptions with the entry points that need no
// platform; Avalonia's platform, without its app delegate or scene delegate, and then the
// dispatcher's entry point; the call that turns off Mono's crash chaining; then the native host,
// whose interface version is checked before pp_init, which installs the signal dispatcher; and the
// frame of the pages over the device's services.
// The device test flavor adds its developer menu through AddDeveloperMenu, which only its own
// sources implement (tests/device).
internal static partial class CompositionRoot
{
    private const string LogSource = nameof(CompositionRoot);

    // The folder of the log files below Library/Caches/Paneport/, which the device test flavor's Previous run page reads too.
    private const string LogsFolderName = "logs";

    // The name under which Steam lists the app's sign-ins: fixed text, never the device's name.
    private const string SteamDeviceName = "Paneport (iPhone)";

    // The hold that keeps the downloads waiting while a game runs; it lives as long as the app.
    private static GameDownloadHold? s_gameHold;

    // What writes the changes of the phone's network into the log and tells the Steam session and the downloads of
    // them; it lives as long as the app.
    private static NetworkWatch? s_networkWatch;

    // What tells the source of the phone's address of its Wi-Fi; it lives as long as the app.
    private static WifiWatch? s_wifiWatch;

    public static AppComposition Compose()
    {
        FollowTheAppsLanguage();
        ILog log = new ConsoleLog();
        try
        {
            var root = ContainerFolders.FindRoot();
            log = OpenLog(root);
            return Compose(root, log);
        }
        catch (Exception exception)
        {
            // A failure at launch shows its message in place of the pages rather than ending the
            // app before anything is on screen. Only the type is logged; the message can hold a path.
            log.Write(LogLevel.Error, LogSource, $"Startup failed with {exception.GetType().Name}.");
            return AppComposition.Failed(StartTexts.CouldNotStart(exception.GetType().Name), log);
        }
    }

    // iOS picks the app's language from those that Info.plist names, and its own buttons use it. .NET takes
    // the phone's first language, which may be one that the app does not have, so the texts follow iOS's choice.
    // But iOS takes English for a phone in Traditional Chinese, whose readers can read the Chinese texts.
    private static void FollowTheAppsLanguage()
    {
        if (UiLanguage.IsChinese || NSBundle.MainBundle.PreferredLocalizations is not [{ Length: > 0 } language, ..])
        {
            return;
        }

        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo(language);
        }
        catch (CultureNotFoundException)
        {
            // The texts keep the language that .NET took.
        }
    }

    private static AppComposition Compose(string root, ILog log)
    {
        // Set before any view exists, so that a binding error in a page reaches the log.
        Logger.Sink = new AvaloniaLogForwarder(log);
        log.Write(LogLevel.Information, LogSource, $"Paneport is starting. UI culture: {CultureInfo.CurrentUICulture.Name}.");

        var files = new PhysicalFileSystem();
        var storage = new StorageBootstrap(root, files, new BackupMarks(), log);
        storage.Run();
        var crashFolder = storage.PathOf(StorageLayout.Caches);
        var crashRecords = new CrashRecordStore(crashFolder, files, log);
        crashRecords.ReadAtLaunchAsync(CancellationToken.None).GetAwaiter().GetResult();

        // The record of an unhandled managed exception (managed-exception-record.md section 3). It
        // comes after the previous run's records are read, so that it never touches them, and before
        // anything that can throw on a thread of its own. The build stamp is read once, for the record
        // and for Diagnostics. The key function lets the recorder see that the Objective-C exception
        // of a round trip is the one it has already recorded. The entry points only record: none
        // marks an exception handled or changes the runtime's mode, so the app still ends. They stay
        // installed for the life of the process, so their subscriptions are not kept.
        var build = BuildInfo.Read();
        var recorder = new ManagedExceptionRecorder(
            crashFolder, files, log, build, TimeProvider.System, NativeBoundaryExceptions.KeyOf);
        ManagedExceptionEvents.Install(recorder, log);
        NativeBoundaryExceptions.Install(recorder);

        // Avalonia's platform starts without a lifetime: the root view controller hosts the
        // overlay's AvaloniaView itself, so no app delegate or scene delegate of Avalonia's is used.
        AppBuilder.Configure<App>().UseiOS().SetupWithoutStarting();

        // The dispatcher exists once the platform has started. Its filter sees the exceptions of
        // posted work and of input before they reach native code; the filter leaves RequestCatch
        // alone, so the dispatcher never catches them.
        DispatcherExceptionFilter.Install(Dispatcher.UIThread, recorder);

        // C-0005 section 4 turns Mono's crash chaining off. Mono then chains a fault in native
        // code, or on a thread it does not know, to the handler it found when it started, the
        // host's last-resort handler, which writes the crash record. A SIGILL, and a fault in
        // managed code that is no null reference, end in Mono's own crash path instead, for which
        // the dispatcher writes the record first (signals.md section 5). The runtime runs;
        // pp_init comes next.
        var crashChaining = CrashChainingState.Run(MonoRuntime.TurnOffCrashChaining, log);

        // What a session prints to descriptor 2 goes to its record alone. The device test flavor keeps
        // it in the log file too, for its Previous run page; never in the console log that stands in
        // for the file, since the system may print that log to descriptor 2, and each line would then
        // come back as a new one.
        var logCaptured = false;
        AskToLogCapturedLines(ref logCaptured);
        var nativeHost = new InteropNativeHost();
        var start = HostStartup.Start(
            nativeHost, crashFolder, new AvaloniaUiDispatcher(), log, logCaptured && log is FileLog);
        if (start.Host is not { } host)
        {
            return AppComposition.Failed(start.FailureMessage ?? StartTexts.CannotStart, log);
        }

        // The template prefix is a folder tree in the bundle (C-0009 section 4). The install runs on a
        // worker thread and the main thread never waits for it; a bundle without a template, such as
        // today's, makes it report that and do nothing.
        var prefixTemplate = Path.Combine(NSBundle.MainBundle.BundlePath, "wine", "prefix-template");
        var prefixes = new PrefixInstaller(
            root,
            prefixTemplate,
            new PhysicalPrefixFiles(),
            new BackupMarks(),
            log,
            DeviceFreeSpace.Of);
        var prefixInstall = prefixes.InstallAsync(PrefixNames.Shared, CancellationToken.None);

        // Follows the governor's pressure and thermal events for the life of the app, which holds it
        // through the host's event; the first read picks up what changed before it.
        // The performance HUD and the session records read it too.
        var memoryWatch = new MemoryWatch(host, log);
        memoryWatch.Refresh();
        var device = new DeviceInfo(nativeHost, log);
        var memory = new MemoryMonitor(host, device, TimeProvider.System, log);
        var entitlements = EntitlementReport.Read(OpenExecutable, ReadEmbeddedProfile, log);
        var diagnostics = new DiagnosticsSources(
            memory, device, build, entitlements, crashRecords, storage.Inspect, crashChaining);
        // The list of verified iOS builds ships in the bundle as compat/ios-builds.json (C-0006 section 6);
        // a missing or unreadable one counts as empty. The bundle identifier is null only if the system
        // gives none, which makes Enable JIT fail without ending startup.
        var verifiedBuilds = VerifiedIosBuilds.Load(
            Path.Combine(NSBundle.MainBundle.BundlePath, "compat", "ios-builds.json"), log);
        var jit = new JitFlow(
            host, new UrlOpener(), verifiedBuilds, NSBundle.MainBundle.BundleIdentifier, Environment.ProcessId, TimeProvider.System, log);
        var settings = new FileSettingsStore(storage.PathOf(StorageLayout.Settings), files, log);
        var userDefaults = new FileUserDefaultsStore(storage.PathOf(StorageLayout.Settings), files, log, settings);
        // The compatibility database: the bundled snapshot, which ships as compat/titles in the
        // bundle (C-0009 section 4), the user's defaults and the device's own layer
        // (docs/design/compat-db.md), with what Steam said of the installed titles.
        var libraryFolders = new LibraryFolders(storage.PathOf(StorageLayout.Library), storage.PathOf(StorageLayout.Downloads));
        // The phone's first language, which the programs take while the user chose none, and by which the
        // file manager reads the old names of an archive. Not the culture of the texts, which follows the
        // languages that the app has (FollowTheAppsLanguage).
        var phoneLanguage = NSLocale.PreferredLanguages is [{ Length: > 0 } first, ..] ? first : null;
        var compat = new CompatDatabase(
            new BundledSnapshot(Path.Combine(NSBundle.MainBundle.BundlePath, "compat", "titles")),
            new DeviceLayerStore(storage.PathOf(StorageLayout.Compat)),
            userDefaults,
            new InstalledSteamFactsSource(files, libraryFolders),
            phoneLanguage);
        // A copy of a game's files keeps the screen on and asks for background time (session-flow.md section 2.2).
        var copyHold = new CopyHold(new AvaloniaUiDispatcher(), ScreenAwake.Shared, new DeviceBackgroundTime(), log);
        var ownRates = new FileOwnRateStore(storage.PathOf(StorageLayout.Settings), files, log);
        // When each title was last used, which orders the native shelf (native-pages.md section 7).
        var lastUsed = new FileLastUsedStore(storage.PathOf(StorageLayout.Settings), files, TimeProvider.System, log);
        // The user's own control presets (docs/design/control-presets.md).
        var controlPresets = new ControlPresetStore(storage.PathOf(StorageLayout.Controls), files, log);
        var importer = new GameImporter(
            root, storage, compat, DeviceFreeSpace.Of, log, copyHold, ownRates, lastUsed, controlPresets,
            Path.Combine(NSBundle.MainBundle.BundlePath, GameCheck.FolderName));
        // Keeps the renames of the file manager and a launch apart, and what reads the games' files for
        // long from the deletion of a title's Windows files.
        var fileGate = new FileWorkGate();
        // One audio session for the app, whether a game or the console starts the Windows session.
        var audio = new GameAudioSession(log);
        // The scene delegate reports to it, and the input of a game follows the scene (input.md section 7).
        var lifecycle = new AppLifecycle();
        var presence = new DevicePresence(lifecycle);
        // The address at which a computer in the same Wi-Fi reaches the phone (receiving.md section 3).
        var phoneAddress = new PhoneAddressSource(log);
        s_wifiWatch = TryWatchWifi(phoneAddress, log);
        // The Steam service and the Steam library of M7.1, made once for the app. A failure leaves the app
        // as it was before the library: signed out, with no Steam library.
        var tokens = new SecureTokenStore(new KeychainItemStore(), log);
        // Valve's cached login state goes at launch, after a session and at sign-out (C-0007 section 3).
        var valveCache = new ValveClientCache(storage.PathOf(StorageLayout.Prefixes), log);
        // The network's changes stand in the log beside what the Steam service says
        // (steam-service.md section 8).
        s_networkWatch = TryWatchNetwork(log);
        var steam = TryCreateSteam(storage, files, tokens, compat, valveCache, log);
        // The classifier of installed Steam titles and what a launch of one asks (steam-classification.md
        // sections 6 and 9). It reads the app manifests and the install folders and writes only the
        // device layer of the compatibility database.
        // A failure leaves Steam titles unclassified and unstartable, and the app runs on.
        SteamTitleClassifier? classifier = null;
        SteamLaunchSource? steamLaunch = null;
        if (steam.Library is { } steamTitles)
        {
            try
            {
                var installs = new AppManifestInstalls(libraryFolders, files, log);
                classifier = new SteamTitleClassifier(compat, installs, log);
                var programFiles = new ProgramFilesCheck(libraryFolders, files, log);
                steamLaunch = new SteamLaunchSource(steamTitles, classifier, compat, installs, programFiles);
                classifier.Follow(steamTitles);
            }
            catch (Exception exception)
            {
                log.Write(LogLevel.Error, LogSource, $"Creating the classifier of Steam titles failed with {exception.GetType().Name}.");
                classifier?.Dispose();
                classifier = null;
                steamLaunch = null;
            }
        }

        // What signs Steam off for the Dock host and back on after it (C-0007 section 4), and the Dock path
        // of a launch around it (docs/design/dock-host.md section 4).
        // Both use the one channel that carries the token to the host.
        var dockTokens = new HostDockTokenChannel(log);
        IDockSteamHandoff dockHandoff = steam is { Services: { } dockServices, Library: { } dockLibrary }
            ? dockServices.CreateDockHandoff(dockLibrary, dockTokens)
            : new NoDockSteamHandoff();
        var dockPath = ComposeDock(root, tokens, dockHandoff, dockTokens, log);
        var games = ComposeGames(
            new GameParts(host, jit, prefixes, compat, importer, settings, memoryWatch, device, diagnostics.Build, entitlements, audio, lifecycle, steamLaunch, valveCache, dockPath, crashRecords, ownRates, tokens, fileGate, controlPresets, root, storage, phoneAddress, presence),
            storage.PathOf(StorageLayout.Caches),
            log,
            out var gameInput);

        // It writes those times whichever page is shown. The events of its sources hold it, and it listens
        // before the library starts, whose first list is no arrival.
        _ = new LastUsedRecorder(lastUsed, steam.Library, games.Controller, steam.Services?.Service);
        // Read on worker threads. The files and the covers ask it.
        Func<bool> gameRuns = () => IsSessionOf(games.Controller);
        var covers = CreateCovers(steam, storage, () => !gameRuns(), log);
        // The file manager of the Files tab (docs/design/file-manager.md). It asks on its worker thread whether a
        // Windows session is there, and classifies a Steam title again after files in its folder changed.
        var imported = new ImportedLibrary(compat, importer, log);
        var fileManager = new FileManager(new FileManagerOptions
        {
            ContainerRoot = root,
            Storage = storage,
            AddedTitles = imported,
            AddedFolderOf = importer.InstallFolderOf,
            IsBeingRemoved = importer.IsRemoving,
            IsDriveBeingDeleted = games.Controller.IsRemovingWindowsFiles,
            SteamLibrary = steam.Library,
            GameRuns = gameRuns,
            Gate = fileGate,
            PhoneLanguage = phoneLanguage,
            LastUsed = lastUsed,
            CopyHold = copyHold,
            ClassifyAgain = classifier is { } again
                ? appId => again.ClassifyAsync(appId, CancellationToken.None)
                : null,
            FreeBytes = DeviceFreeSpace.Of,
            Log = log,
        });
        // The export of the games' save files to Documents/Saves, which the Files app shows (C-0004
        // section 4). It only reads the prefixes and the titles' folders, whose files the file manager
        // lists for it, so it needs no wait for the prefixes' install. The template in the bundle tells
        // it what came with a prefix.
        var saveExporter = new SaveExporter(
            root, new PhysicalPrefixFiles(), DeviceFreeSpace.Of, TimeProvider.System, log, work: fileGate,
            written: fileManager, downloads: steam.Library, copyHold: copyHold, templateFolder: prefixTemplate);
        // While the player wants downloads on Wi-Fi only, they wait as long as the phone uses its cellular data
        // (library-and-downloads.md section 12).
        var wifiOnly = steam.Library is { } downloads
            ? new WifiOnlyDownloads(downloads, settings, () => s_networkWatch is { UsesCellularData: true }, log)
            : null;
        if (wifiOnly is not null && s_networkWatch is { } watch)
        {
            watch.CellularDataChanged += (_, _) => wifiOnly.NetworkChanged();
        }

        var services = new AppServices(
            host: host,
            library: imported,
            steam: (ISteamService?)steam.Services?.Service ?? new SignedOutSteamService(),
            settings: settings,
            userDefaults: userDefaults,
            tokens: tokens,
            log: log,
            diagnostics: diagnostics,
            jit: jit)
        {
            Games = games,
            Files = fileManager,
            FilePages = new DeviceFilePages(() => AppDelegate.Composition?.Screen),
            TextClipboard = new DeviceClipboard(),
            SaveExporter = saveExporter,
            InputCheck = new DeviceInputCheck(gameInput, lifecycle, log),
            ValveCache = valveCache,
            DockSteam = dockHandoff,
            LastUsed = lastUsed,
            Presence = presence,

            // The notices that the ios job and the release workflow put into the bundle's licenses
            // folder (release-engineering.md section 1); a build without them shows a message.
            About = new AboutSources(
                BuildInfo.ReadVersion(),
                new FolderNoticeSource(Path.Combine(NSBundle.MainBundle.BundlePath, "licenses")),
                new UrlOpener()),
            SteamLibrary = steam.Library is { } steamLibrary
                ? new SteamLibraryServices(steamLibrary, new AvaloniaUiDispatcher(), compat, TimeProvider.System)
                {
                    Classification = classifier,
                    ClassificationFailed = classifier is null,
                    Games = games,
                    Covers = covers,
                    WifiOnly = wifiOnly,
                }
                : null,
        };

        // Downloads wait from the preparation of a launch on (library-and-downloads.md section 12).
        if (steam.Library is { } library)
        {
            s_gameHold = new GameDownloadHold(games.Controller, library, log);
        }

        // The host reads the debugger flags again on every entry into the foreground, which is how the
        // app sees StikDebug attach while it was away (C-0006 section 3 step 1).
        lifecycle.EnteredForeground += (_, _) => jit.NoteForeground();
        lifecycle.EnteredForeground += (_, _) => copyHold.EnteredForeground();

        // The Steam library and service follow the app's foreground and background (ios-app-head.md section 3), and the
        // service the changes of the network, except while a game starts or runs (steam-service.md section 4).
        // Before any download goes on, the choice of the network counts, and what a work on files left when the app ended
        // in the middle of it is put right.
        var steamLifecycle = steam.Services is { } steamServices
            ? new SteamAppLifecycle(
                steam.Library, steamServices.Service, steamServices.Service.NotifyForegroundReturned, log, async () =>
                {
                    await (wifiOnly?.LoadAsync(CancellationToken.None) ?? Task.CompletedTask).ConfigureAwait(false);
                    await fileManager.RecoverAsync().ConfigureAwait(false);
                })
            {
                TellOfNetworkChange = steamServices.Service.NotifyNetworkChanged,
                GameRuns = gameRuns,
            }
            : null;
        if (steamLifecycle is { } followed)
        {
            lifecycle.EnteredForeground += (_, _) => followed.EnteredForeground();
            lifecycle.EnteredBackground += (_, _) => followed.EnteredBackground();
            if (s_networkWatch is { } network)
            {
                network.Changed += (_, _) => followed.NetworkChanged();
                games.Controller.LaunchSession.Changed += (_, _) => followed.GameChanged();
                games.Controller.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName is nameof(GameSessionController.Phase))
                    {
                        followed.GameChanged();
                    }
                };
            }
        }

        var context = new DeveloperContext(
            services,
            lifecycle,
            storage.PathOf(StorageLayout.Downloads),
            storage.PathOf(StorageLayout.Caches),
            prefixes.PathOf(PrefixNames.Shared),
            prefixInstall,
            audio,
            gameInput,
            root,
            prefixes,
            tokens,
            steam.Services,
            steamLifecycle?.ResumedAtStart);
        Func<INavigator, PageViewModel>? developerPage = null;
        AddDeveloperMenu(context, ref developerPage);
        var frame = new FrameViewModel(services, new MainQueueDispatcher(), TimeProvider.System, developerPage);
        var run = new AppStart(
            memory, (tick, interval) => DispatcherTimer.Run(tick, interval), valveCache, log, dockPath.Drive, importer,
            prefixNotes: services.PrefixNotes, files: fileManager, receiver: games.FileReceiver);

        // The library starts on a worker and the saved sign-in follows it; nothing here waits for either.
        _ = steamLifecycle?.StartAsync();
        return AppComposition.Running(frame, run, prefixInstall, log, lifecycle);
    }

    // The Steam service and the Steam library, which exist together or not at all.
    private sealed record SteamParts(SteamServices? Services, SteamLibrary? Library);

    // What the game services are made of.
    private sealed record GameParts(
        IRuntimeHost Host,
        JitFlow Jit,
        IPrefixInstaller Prefixes,
        CompatDatabase Compat,
        GameImporter Importer,
        ISettingsStore Settings,
        MemoryWatch Memory,
        IDeviceInfo Device,
        BuildStamp Build,
        IReadOnlyList<EntitlementReading> Entitlements,
        GameAudioSession Audio,
        AppLifecycle Lifecycle,
        ISteamLaunchSource? Steam,
        IValveClientCacheCleaner ValveCache,
        DockServices Dock,
        CrashRecordStore CrashRecords,
        IOwnRateStore OwnRates,
        SecureTokenStore Tokens,
        FileWorkGate Files,
        ControlPresetStore ControlPresets,
        string Root,
        StorageBootstrap Storage,
        ILocalAddressSource PhoneAddress,
        IAppPresence Presence);

    // Whether a Windows session starts or runs. Any thread asks it.
    private static bool IsSessionOf(GameSessionController controller) =>
        FileManager.IsSession(controller.Phase, controller.LaunchSession.Holder);

    // The Dock path of a launch. The bundle's dockhost folder holds the Dock host (C-0009 section 4); a
    // build without it, or whose pin table is empty, starts no title on this path.
    private static DockServices ComposeDock(
        string root, ITokenStore tokens, IDockSteamHandoff handoff, IDockTokenChannel channel, ILog log)
    {
        var shipped = ClientPins.LoadShipped();
        if (shipped.Problem is { } problem)
        {
            log.Write(LogLevel.Error, LogSource, $"The client pins were refused: {problem}");
        }

        var pins = shipped.TableOrEmpty;

        // The handler that .NET for iOS uses by default cannot be used, as for Steam's content. The client
        // lives as long as the app.
        var packages = new ClientPackageDownloader(
            pins, new HttpClientPackageSource(new HttpClient(new SocketsHttpHandler())), new PhysicalClientPackageFiles(), root, log);
        return new DockServices
        {
            Readiness = new DockReadinessCheck(pins, packages, tokens, log),
            Download = new DockClientDownload(pins, packages, new AvaloniaUiDispatcher(), TimeProvider.System, log),
            Client = new DockClientPreparer(new ClientInstaller(pins, root, new BackupMarks(), log)),
            Drive = new DockLibraryDrive(root, log),
            Handoff = handoff,
            Tokens = channel,
            HostFolder = Path.Combine(NSBundle.MainBundle.BundlePath, "dockhost"),
        };
    }

    // The launch flow of this run and what goes with it (docs/design/session-flow.md). The screens
    // are reached lazily, since the root view controller does not exist yet.
    private static GameServices ComposeGames(GameParts parts, string caches, ILog log, out DeviceGameInput gameInput)
    {
        Func<RootViewController?> screen = () => AppDelegate.Composition?.Screen;
        var dispatcher = new AvaloniaUiDispatcher();
        // The router decides what reaches the game; the capture and the touches feed it, and the sink
        // gives it to the host (docs/design/input.md section 1).
        var input = new GameInputRouter(new HostInputSink(log), TimeProvider.System, DeviceGameInput.RunLater);
        gameInput = new DeviceGameInput(input, new GameInputCapture(input, log), parts.Lifecycle);
        var keyboard = new GameKeyboard(input, TimeProvider.System, DeviceGameInput.RunLater);
        var kept = new TitlePlaySettings(parts.Compat, log, parts.ControlPresets, parts.Settings);
        GameSessionController? controller = null;
        SessionMonitor? monitor = null;
        var gameScreen = new DeviceGameScreen(
            screen,
            () => new GameOverlayViewModel(
                controller!, monitor!, input, keyboard, kept, clipboard: new DeviceClipboard()),
            () => monitor!,
            gameInput,
            log);
        var frames = new DeviceFrameSource();
        controller = new GameSessionController(
            parts.Compat,
            parts.Importer,
            parts.Host,
            parts.Jit,
            parts.Prefixes,
            new DeviceGameSession(NSBundle.MainBundle.BundlePath, parts.Audio),
            gameScreen,
            parts.Settings,
            Path.Combine(caches, "shaders"),
            dispatcher,
            TimeProvider.System,
            log,
            parts.Steam,
            parts.ValveCache,
            parts.Dock,
            frames: frames,
            closer: input,
            ownRates: parts.OwnRates,
            files: parts.Files,
            ownPresets: parts.ControlPresets);
        var records = new SessionRecordStore(Path.Combine(caches, "sessions"), log);
        monitor = new SessionMonitor(
            controller,
            frames,
            parts.Memory,
            parts.Host,
            parts.Device,
            parts.Build,
            parts.Entitlements,
            records,
            dispatcher,
            TimeProvider.System,
            log,
            input: input,
            threadTimes: new DeviceThreadTimeSource(),
            ownRates: parts.OwnRates,
            graphicsMemory: new DeviceGraphicsMemory());

        // A trip out of the app spoils no frame time and shows in the record (session-flow.md section 8).
        parts.Lifecycle.Deactivated += (_, _) => monitor.NotePresence(AppPresence.Inactive);
        parts.Lifecycle.EnteredBackground += (_, _) => monitor.NotePresence(AppPresence.Background);
        parts.Lifecycle.Activated += (_, _) => monitor.NotePresence(AppPresence.Active);
        return new GameServices
        {
            Compat = parts.Compat,
            Importer = parts.Importer,
            Controller = controller,
            Monitor = monitor,
            Records = records,
            Input = input,
            Exit = new DeviceAppExit(log),

            // What receives a game from a computer's browser while its page is open (receiving.md section 8).
            FileReceiver = new FileReceiver(new FileReceiverOptions
            {
                ContainerRoot = parts.Root,
                Storage = parts.Storage,
                Gate = parts.Files,
                GameRuns = () => IsSessionOf(controller),
                FreeBytes = DeviceFreeSpace.Of,
                Address = parts.PhoneAddress,
                Dispatcher = new MainQueueDispatcher(),
                Time = TimeProvider.System,
                Log = log,
                Presence = parts.Presence,
                Awake = ScreenAwake.Shared,
            }),
            Picker = new DeviceFolderPicker(screen),
            Share = new DeviceFileShare(screen),
            CreateRedactor = CreateRedactor,
            ReadAccountName = parts.Tokens.ReadAccountNameAsync,

            // What an export holds besides the session's record (session-flow.md section 8).
            Export = new ExportContext
            {
                Build = parts.Build,
                Device = parts.Device,
                CrashRecords = parts.CrashRecords,
                Jit = parts.Jit,
                Log = log as IFlushableLog,
                LogFiles = [.. FileLog.FileNames.Select(name => Path.Combine(caches, LogsFolderName, name))],
            },
        };
    }

    // Creates the Steam service over SteamKit2 for the whole app. The device test flavor's Steam gate
    // page uses this one, so that there is never a second client with the same login; it calls this
    // only when the context has none.
    internal static SteamServices CreateSteamServices(ILog log, ITokenStore tokens, string downloadsFolder) =>
        SteamServices.Create(new SteamServiceOptions
        {
            Log = log,
            Tokens = tokens,
            DeviceName = SteamDeviceName,
            DownloadsFolder = downloadsFolder,
            MachineIdentity = MachineIdentity.LoadOrCreateAsync(new KeychainItemStore(), CancellationToken.None).GetAwaiter().GetResult(),
        });

    // Follows the phone's network. A failure is logged by its type, and the app runs on without the
    // lines.
    private static NetworkWatch? TryWatchNetwork(ILog log)
    {
        try
        {
            return new NetworkWatch(log);
        }
        catch (Exception exception)
        {
            log.Write(LogLevel.Warning, LogSource, $"Watching the network failed with {exception.GetType().Name}.");
            return null;
        }
    }

    // Follows the phone's Wi-Fi for its address. Without it the address is still looked up each time that it is asked.
    private static WifiWatch? TryWatchWifi(PhoneAddressSource addresses, ILog log)
    {
        try
        {
            return new WifiWatch(addresses, log);
        }
        catch (Exception exception)
        {
            log.Write(LogLevel.Warning, LogSource, $"Watching the Wi-Fi failed with {exception.GetType().Name}.");
            return null;
        }
    }

    // Makes the Steam service and the Steam library, and registers the background task with iOS.
    // Any failure is logged by its type and leaves the app signed out, with no Steam library.
    private static SteamParts TryCreateSteam(
        StorageBootstrap storage,
        IFileSystem files,
        ITokenStore tokens,
        CompatDatabase compat,
        ValveClientCache valveCache,
        ILog log)
    {
        SteamServices? services = null;
        try
        {
            services = CreateSteamServices(log, tokens, storage.PathOf(StorageLayout.Downloads));

            // The identifier must be registered before the launch ends, and only once.
            var scheduler = new ContinuedTaskScheduler(log);
            scheduler.Register();
            var library = new SteamLibrary(new SteamLibraryOptions
            {
                Folders = new LibraryFolders(storage.PathOf(StorageLayout.Library), storage.PathOf(StorageLayout.Downloads)),
                Files = files,
                CacheFolder = storage.PathOf(StorageLayout.Caches),
                Source = services.LibrarySource,
                Content = services.ContentSource,
                Steam = services.Service,
                Compat = compat,
                FreeBytes = DeviceFreeSpace.Of,
                MarkBackups = () => MarkBackups(storage, log),
                Time = TimeProvider.System,
                Log = log,
                Background = new ContinuedDownloadTask(scheduler, TimeProvider.System, log),
            });
            valveCache.RegisterSignOutStep(library);
            return new SteamParts(services, library);
        }
        catch (Exception exception)
        {
            log.Write(LogLevel.Error, LogSource, $"Creating the Steam library failed with {exception.GetType().Name}.");
            services?.Dispose();
            return new SteamParts(null, null);
        }
    }

    // The covers of Steam titles (docs/design/library-and-downloads.md section 17). Like the recorder of the times, it
    // follows the account before the library starts, and lives as long as the app.
    private static CoverStore? CreateCovers(SteamParts steam, StorageBootstrap storage, Func<bool> mayLoad, ILog log)
    {
        if (steam is not { Services.Service: { } account, Library: { } library })
        {
            return null;
        }

        var covers = new CoverStore(
            storage.PathOf(StorageLayout.Caches),
            new HttpCoverSource(HttpCoverSource.CreateClient()),
            mayLoad,
            TimeProvider.System,
            log);
        covers.Follow(library, account);
        covers.Emptied += static (_, _) => OwnCover.Forget();
        return covers;
    }

    // Renews the backup marks of the library and the downloads after files were replaced. iOS treats
    // the mark as guidance, so a failure only costs a line in the log.
    private static void MarkBackups(StorageBootstrap storage, ILog log)
    {
        try
        {
            storage.MarkAgain(StorageLayout.Library);
            storage.MarkAgain(StorageLayout.Downloads);
        }
        catch (IOException exception)
        {
            log.Write(LogLevel.Warning, LogSource, $"Marking the library for backups failed with {exception.GetType().Name}.");
        }
    }

    // What takes the personal data out of text that leaves the device, with the values that only
    // the app can name: the device's name, the host name that iOS makes from it and the re-signed
    // bundle identifier (session-flow.md section 8). On the main thread, where UIKit is asked for the name.
    private static PersonalDataRedactor CreateRedactor() =>
        new([UIDevice.CurrentDevice.Name, Environment.MachineName, NSBundle.MainBundle.BundleIdentifier ?? string.Empty]);

    // The device test flavor's developer menu (tests/device). The main app has no implementation,
    // so the call compiles to nothing there.
    static partial void AddDeveloperMenu(DeveloperContext context, ref Func<INavigator, PageViewModel>? developerPage);

    // Whether the log keeps the lines of descriptor 2, which only the device test flavor asks for.
    static partial void AskToLogCapturedLines(ref bool logCaptured);

    // The log file below Library/Caches/Paneport/, or the console when it cannot be opened.
    private static ILog OpenLog(string root)
    {
        try
        {
            return new FileLog(Path.Combine(StorageLayout.PathOf(root, StorageLayout.Caches), LogsFolderName), TimeProvider.System);
        }
        catch (Exception exception)
        {
            var fallback = new ConsoleLog();
            fallback.Write(LogLevel.Error, LogSource, $"Opening the log file failed with {exception.GetType().Name}.");
            return fallback;
        }
    }

    private static Stream OpenExecutable() =>
        new FileStream(
            NSBundle.MainBundle.ExecutablePath ?? throw new FileNotFoundException("The bundle names no executable."),
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read);

    // The profile that the user's sideloading tool embeds when it re-signs the app; an ad-hoc-signed
    // build from CI has none.
    private static byte[]? ReadEmbeddedProfile()
    {
        var path = Path.Combine(NSBundle.MainBundle.BundlePath, "embedded.mobileprovision");
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }
}
