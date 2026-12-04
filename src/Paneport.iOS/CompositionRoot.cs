// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Logging;
using Avalonia.Threading;
using Foundation;
using Paneport.Core;
using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Memory;
using Paneport.Core.Prefixes;
using Paneport.Core.Security;
using Paneport.Core.Settings;
using Paneport.Core.Steam;
using Paneport.Core.Storage;
using Paneport.Core.ViewModels;
using Paneport.Interop;
using Paneport.UI;

namespace Paneport.IOS;

// Wires the iOS head by hand, at launch, on the main thread (ios-app-head.md section 3): the
// storage folders and the log first, so that every later step can log; the previous run's crash
// records; the recorder of unhandled managed exceptions with the entry points that need no
// platform; Avalonia's platform, without its app delegate or scene delegate, and then the
// dispatcher's entry point; the call that turns off Mono's crash chaining; then the native host,
// whose interface version is checked before pp_init, which installs the signal dispatcher; and the
// shell over the device's services.
// The device test flavor adds its developer menu through AddDeveloperMenu, which only its own
// sources implement (tests/device).
internal static partial class CompositionRoot
{
    private const string LogSource = nameof(CompositionRoot);

    public static AppComposition Compose()
    {
        ILog log = new ConsoleLog();
        try
        {
            var root = ContainerFolders.FindRoot();
            log = OpenLog(root);
            return Compose(root, log);
        }
        catch (Exception exception)
        {
            // A failure at launch shows its message in place of the shell rather than ending the
            // app before anything is on screen. Only the type is logged; the message can hold a path.
            log.Write(LogLevel.Error, LogSource, $"Startup failed with {exception.GetType().Name}.");
            return AppComposition.Failed($"Paneport could not start ({exception.GetType().Name}).", log);
        }
    }

    private static AppComposition Compose(string root, ILog log)
    {
        // Set before any view exists, so that a binding error in a page reaches the log.
        Logger.Sink = new AvaloniaLogForwarder(log);
        log.Write(LogLevel.Information, LogSource, "Paneport is starting.");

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
        // shell's AvaloniaView itself, so no app delegate or scene delegate of Avalonia's is used.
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

        var nativeHost = new InteropNativeHost();
        var start = HostStartup.Start(nativeHost, crashFolder, new AvaloniaUiDispatcher(), log);
        if (start.Host is not { } host)
        {
            return AppComposition.Failed(start.FailureMessage ?? "Paneport cannot start.", log);
        }

        // The template prefix is a folder tree in the bundle (C-0009 section 4). The install runs on a
        // worker thread and the main thread never waits for it; a bundle without a template, such as
        // today's, makes it report that and do nothing.
        var prefixes = new PrefixInstaller(
            root,
            Path.Combine(NSBundle.MainBundle.BundlePath, "wine", "prefix-template"),
            new PhysicalPrefixFiles(),
            new BackupMarks(),
            log);
        var prefixInstall = prefixes.InstallAsync(PrefixNames.Shared, CancellationToken.None);

        // Follows the governor's pressure and thermal events for the life of the app, which holds it
        // through the host's event; the first read picks up what changed before it.
        new MemoryWatch(host, log).Refresh();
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
        var services = new AppServices(
            host: host,
            library: new EmptyLibraryService(),
            steam: new SignedOutSteamService(),
            settings: new FileSettingsStore(storage.PathOf(StorageLayout.Settings), files, log),
            tokens: new SecureTokenStore(new KeychainItemStore(), log),
            log: log,
            diagnostics: diagnostics,
            jit: jit);

        // The Steam service of SteamKit2 stays out of the main app's launch until its sign-in pages
        // come (M7.1); the device test flavor creates it for the Steam gate page (steam-service.md).
        var lifecycle = new AppLifecycle();

        // The host reads the debugger flags again on every entry into the foreground, which is how the
        // app sees StikDebug attach while it was away (C-0006 section 3 step 1).
        lifecycle.EnteredForeground += (_, _) => jit.NoteForeground();
        var context = new DeveloperContext(
            services,
            lifecycle,
            storage.PathOf(StorageLayout.Downloads),
            storage.PathOf(StorageLayout.Caches),
            prefixes.PathOf(PrefixNames.Shared),
            prefixInstall);
        Func<INavigator, PageViewModel>? developerPage = null;
        AddDeveloperMenu(context, ref developerPage);
        var shell = new ShellViewModel(services, developerPage);
        var run = new AppStart(shell, memory, (tick, interval) => DispatcherTimer.Run(tick, interval));
        return AppComposition.Running(shell, run, prefixInstall, log, lifecycle);
    }

    // The device test flavor's developer menu (tests/device). The main app has no implementation,
    // so the call compiles to nothing there.
    static partial void AddDeveloperMenu(DeveloperContext context, ref Func<INavigator, PageViewModel>? developerPage);

    // The log file below Library/Caches/Paneport/, or the console when it cannot be opened.
    private static ILog OpenLog(string root)
    {
        try
        {
            return new FileLog(Path.Combine(StorageLayout.PathOf(root, StorageLayout.Caches), "logs"), TimeProvider.System);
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
