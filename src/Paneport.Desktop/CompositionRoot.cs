// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Logging;
using Avalonia.Threading;
using Paneport.Core;
using Paneport.Core.About;
using Paneport.Core.Compat;
using Paneport.Core.Diagnostics;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;
using Paneport.Core.Storage;
using Paneport.Core.ViewModels;
using Paneport.Desktop.Fakes;
using Paneport.Steam;
using Paneport.UI;
using Paneport.UI.Views;

namespace Paneport.Desktop;

// Wires the desktop head by hand: the log, the fakes, the shell over them, and the window that
// hosts the shell's view. The iOS head does the same with the device implementations.
internal static class CompositionRoot
{
    // The name under which Steam lists the desktop run's sign-ins: fixed text, never the computer's name.
    private const string SteamDeviceName = "Paneport (desktop head)";

    // Where the gate page says the saved sign-in is kept (C-0007 section 3).
    private const string SteamTokenKept = "in memory only, for this run";

    // How long closing the window waits for the Steam library to stop its downloads.
    private static readonly TimeSpan s_shutdownWait = TimeSpan.FromSeconds(5);

    // Without a chosen folder the head shows the sample titles and has no Steam library. With one, the real
    // Steam library works below that folder (app-shell.md), and no sample title stands among the
    // account's own; the sign-in stays in memory either way.
    public static Window CreateMainWindow(DesktopFolderChoice folders)
    {
        ArgumentNullException.ThrowIfNull(folders);
        var log = new ConsoleLog();

        // Set before any view exists, so that a binding error in a page reaches the terminal.
        Logger.Sink = new AvaloniaLogForwarder(log);

        var host = new FakeRuntimeHost();
        new MemoryWatch(host, log).Refresh();
        var device = new DesktopDevice();
        var memory = new MemoryMonitor(host, device, TimeProvider.System, log);
        var diagnostics = new DiagnosticsSources(
            memory,
            device,
            DesktopBuild,
            entitlements: [],
            crashRecords: null,
            storage: () => []);
        // The Steam service on SteamKit2, for the developer Steam page of the desktop run (L2 brief,
        // M2.3). Its sign-in stays in memory for this run and is never written to disk
        // (C-0007 section 3); SteamKit2 derives the machine identity from this computer's own.
        var tokens = new InMemoryTokenStore();
        var steam = SteamServices.Create(new SteamServiceOptions
        {
            Log = log,
            Tokens = tokens,
            DeviceName = SteamDeviceName,
            DownloadsFolder = folders.DownloadsFolder ?? LocalFolders.Downloads,
        });
        var settings = new InMemorySettingsStore();
        var userDefaults = new InMemoryUserDefaultsStore();
        var library = folders.IsRequested ? CreateLibrary(folders, steam, userDefaults, log) : null;

        // No bundle identifier, no verified builds and no StikDebug: the flow reads no JIT state here,
        // and the JIT setup screen says so.
        var jit = new JitFlow(host, new DesktopUrlOpener(), VerifiedIosBuilds.Empty, null, Environment.ProcessId, TimeProvider.System, log);
        var services = new AppServices(
            host: host,
            library: library is null ? new SampleLibrary() : new EmptyLibraryService(),
            steam: steam.Service,
            settings: settings,
            userDefaults: userDefaults,
            tokens: tokens,
            log: log,
            diagnostics: diagnostics,
            jit: jit)
        {
            // The desktop build is never shipped and carries no notices, so its licenses screen shows
            // a placeholder, and its About section links to the repository without a button.
            About = new AboutSources(new AppVersion("Desktop build", string.Empty), null, null),
            InputCheck = new SampleInputCheck(),
            SteamLibrary = library is null
                ? null
                : new SteamLibraryServices(library.Library, new AvaloniaUiDispatcher(), library.Compat, TimeProvider.System),

            // What signs Steam off for the Dock host and back on after it (C-0007 section 4).
            DockSteam = library is null ? new NoDockSteamHandoff() : steam.CreateDockHandoff(library.Library, new NoDockTokenChannel()),
        };
        var lifecycle = library is null ? null : new SteamAppLifecycle(library.Library, steam.Service, steam.Service.NotifyForegroundReturned, log);

        // The Developer section opens the Steam gate page; one page for the run keeps its results.
        // Its summary goes through the redactor with the computer's name and the user's name.
        var redactor = new PersonalDataRedactor([Environment.MachineName, Environment.UserName]);
        SteamGateViewModel? steamGate = null;
        var shell = new ShellViewModel(
            services,
            _ => steamGate ??= new SteamGateViewModel(
                steam.Service, steam.Gate, SteamTokenKept, DesktopBuild, device, memory, redactor, new AvaloniaUiDispatcher(), log,
                lifecycle?.ResumedAtStart));

        var window = new Window
        {
            Title = "Paneport",
            Width = 1024,
            Height = 720,
            MinWidth = 400,
            MinHeight = 400,
            Content = new MainView { DataContext = shell },
        };

        // Starting once the window is open runs the first load on the UI thread, where the view
        // models live. The memory timeline samples the fake host once a second, as the iOS head
        // samples the device, and the run starts as the iOS head's does.
        var run = new AppStart(
            memory,
            (tick, interval) => DispatcherTimer.Run(tick, interval),
            firstLoad: () => shell.StartCommand.Execute(null));
        window.Opened += (_, _) =>
        {
            run.TryStart();

            // The foreground is always true here. The library starts on a worker, as on the device.
            _ = lifecycle?.StartAsync();
        };
        window.Closed += (_, _) => Shutdown(library?.Library, steam, log);
        return window;
    }

    // The real Steam library over the chosen folder (library-and-downloads.md section 3). The desktop has
    // no background task and no backup marks, and its free space comes from the drive.
    private static DesktopLibrary CreateLibrary(
        DesktopFolderChoice folders, SteamServices steam, InMemoryUserDefaultsStore userDefaults, ConsoleLog log)
    {
        foreach (var path in new[] { folders.LibraryFolder, folders.DownloadsFolder, folders.CacheFolder })
        {
            _ = Directory.CreateDirectory(path!);
        }

        var libraryFolders = new LibraryFolders(folders.LibraryFolder!, folders.DownloadsFolder!);
        var files = new PhysicalFileSystem();
        var compat = new CompatDatabase(
            new BundledSnapshot(LocalFolders.BundledCompatTitles),
            new DeviceLayerStore(LocalFolders.DeviceCompat),
            userDefaults,
            new InstalledSteamFactsSource(files, libraryFolders));
        var library = new SteamLibrary(new SteamLibraryOptions
        {
            Folders = libraryFolders,
            Files = files,
            CacheFolder = folders.CacheFolder!,
            Source = steam.LibrarySource,
            Content = steam.ContentSource,
            Steam = steam.Service,
            Compat = compat,
            FreeBytes = FreeSpace.Of,
            MarkBackups = static () => { },
            Time = TimeProvider.System,
            Log = log,
        });
        return new DesktopLibrary(library, compat);
    }

    // The library goes first, so that a download stops with its state kept and resumes at the next run;
    // the wait is bounded, because a closing window must not hang. Then the connection ends.
    private static void Shutdown(SteamLibrary? library, SteamServices steam, ConsoleLog log)
    {
        if (library is not null)
        {
            try
            {
                if (!Task.Run(async () => await library.DisposeAsync().ConfigureAwait(false)).Wait(s_shutdownWait))
                {
                    log.Write(LogLevel.Warning, nameof(CompositionRoot), "The Steam library did not stop in time.");
                }
            }
            catch (Exception exception)
            {
                log.Write(LogLevel.Warning, nameof(CompositionRoot), $"Stopping the Steam library failed with {exception.GetType().Name}.");
            }
        }

        steam.Dispose();
    }

    // The Steam library and the compatibility database over it, which the pages read.
    private sealed record DesktopLibrary(SteamLibrary Library, CompatDatabase Compat);

    private static BuildStamp DesktopBuild { get; } = new(
        Commit: "None: a local desktop build",
        Version: "Desktop head",
        Configuration:
#if DEBUG
            "Debug",
#else
            "Release",
#endif
        Runtime: "CoreCLR",
        CompilationMode: "Just-in-time",
        Interpreter: "Not used",
        HostImport: "None: fake host");
}
