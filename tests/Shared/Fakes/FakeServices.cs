// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core;
using Paneport.Core.About;
using Paneport.Core.Compat;
using Paneport.Core.Covers;
using Paneport.Core.Diagnostics;
using Paneport.Core.Files;
using Paneport.Core.Input;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Saves;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;
using Paneport.Core.ViewModels;

namespace Paneport.Tests.Fakes;

// One fake for each service the shell needs, so that a test can set them up and check them after.
internal sealed class FakeServices
{
    private JitFlow? _jit;
    private AboutSources? _about;

    public FakeServices()
    {
        UrlOpener = new FakeUrlOpener(Host);
        Memory = new MemoryMonitor(Host, Device, Time, Log);
    }

    public FakeRuntimeHost Host { get; } = new();

    public FakeLibraryService Library { get; } = new(TestTitles.All);

    public FakeSteamService Steam { get; } = new();

    // The Steam library that the pages follow when a test turns UseSteamLibrary on.
    public FakeSteamLibrary SteamLibrary { get; } = new();

    // The dispatcher of the Steam pages; a test runs what it queued with Settle in the UI tests.
    public FakeUiDispatcher Dispatcher { get; } = new();

    public bool UseSteamLibrary { get; set; }

    // The covers of the Steam pages, or null for pages that show none.
    public CoverStore? Covers { get; set; }

    // Whether the phone uses its cellular data, which the switch of the Wi-Fi asks for.
    public bool UsesCellularData { get; set; }

    // Stands in for the fake Steam library where a test shows the pages over the real one.
    public SteamLibraryServices? RealSteamLibrary { get; set; }

    // The compatibility database that the Steam title page reads, or null for none.
    public CompatDatabase? Compat { get; set; }

    // The classification of Steam titles that the title page follows; the pages see it, and Games, only
    // when a test turns UseSteamClassification on, as a head that classifies and starts Steam games.
    public FakeSteamClassification SteamClassification { get; } = new();

    public bool UseSteamClassification { get; set; }

    public FakeSettingsStore Settings { get; } = new();

    public FakeUserDefaultsStore UserDefaults { get; init; } = new();

    // Where the native shelf reads the times of use; none by default.
    public ILastUsedStore? LastUsed { get; set; }

    public FakeTokenStore Tokens { get; } = new();

    public RecordingLog Log { get; } = new();

    public FakeDeviceInfo Device { get; } = new();

    public FakeTimeProvider Time { get; } = new();

    public MemoryMonitor Memory { get; }

    public FakeUrlOpener UrlOpener { get; }

    // The iOS builds that count as verified; set it before the first use of Jit.
    public VerifiedIosBuilds VerifiedBuilds { get; set; } = VerifiedIosBuilds.Empty;

    // The JIT flow, made on first use, so that a test can set the host's status and the verified
    // builds first. Its bundle identifier and process identifier are test values.
    public JitFlow Jit => _jit ??= new JitFlow(Host, UrlOpener, VerifiedBuilds, "com.example.test", 4242, Time, Log);

    public BuildStamp Build { get; set; } = new(
        Commit: "0123456789abcdef0123456789abcdef01234567",
        Version: "0.1.0 (7)",
        Configuration: "Release",
        Runtime: "Mono",
        CompilationMode: "Full ahead-of-time",
        Interpreter: "Off",
        HostImport: "Framework");

    public IReadOnlyList<EntitlementReading> Entitlements { get; set; } = [];

    // What the About section and the licenses screen read: a release's version, no notices and the
    // fake URL opener, made on first use.
    public AboutSources About
    {
        get => _about ??= new(new AppVersion("0.1.0", "123", ReleaseTag: "v0.1.0"), null, UrlOpener);
        set => _about = value;
    }

    public CrashRecordStore? CrashRecords { get; set; }

    public IReadOnlyList<FolderState> Folders { get; set; } = [];

    // The exporter of the Game saves section; none by default, as in a head without prefixes.
    public ISaveExporter? SaveExporter { get; set; }

    // The file manager and iOS's pages for it; without both there is no Files tab.
    public FileManager? Files { get; set; }

    public IFilePages? FilePages { get; set; }

    // What the Input check page reads; none by default, as in a head without input.
    public IInputCheckSource? InputCheck { get; set; }

    // What imports and runs games, for the tests of those pages; none by default.
    public GameServices? Games { get; set; }

    // What says whether the app is in front; nothing by default, which counts as always active.
    public IAppPresence? Presence { get; set; }

    // Stands in for Library where a test lists real imports.
    public ILibraryService? ImportedTitles { get; set; }

    public DiagnosticsSources ToDiagnosticsSources() =>
        new(Memory, Device, Build, Entitlements, CrashRecords, () => Folders);

    // The Settings page over these fakes, with the navigator that opens the JIT setup page.
    public SettingsViewModel ToSettingsViewModel(INavigator navigator) =>
        new(Settings, UserDefaults, Steam, Jit, ToDiagnosticsSources(), navigator, Log, ToSteamLibraryServices(), About, new SavesSection(SaveExporter, Log), InputCheck);

    public SteamLibraryServices? ToSteamLibraryServices() =>
        RealSteamLibrary ?? (UseSteamLibrary
            ? new SteamLibraryServices(SteamLibrary, Dispatcher, Compat, Time)
            {
                Classification = UseSteamClassification ? SteamClassification : null,
                Covers = Covers,
                Games = UseSteamClassification ? Games : null,
                WifiOnly = new WifiOnlyDownloads(SteamLibrary, Settings, () => UsesCellularData, Log),
            }
            : null);

    public AppServices ToAppServices() =>
        new(Host, ImportedTitles ?? Library, Steam, Settings, UserDefaults, Tokens, Log, ToDiagnosticsSources(), Jit) { Games = Games, SteamLibrary = ToSteamLibraryServices(), About = About, SaveExporter = SaveExporter, InputCheck = InputCheck, LastUsed = LastUsed, Files = Files, FilePages = FilePages, Presence = Presence };
}
