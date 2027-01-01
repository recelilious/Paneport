// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using System.Text;
using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Paneport.Core.Security;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;
using Paneport.Core.Tests.Compat;
using Paneport.DeviceTest;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// The first try of the device test flavor (docs/design/dock-host.md section 10), over made-up packages and
// a session that only records its calls. No test opens a network connection.
public sealed class DockTryTests : IDisposable, IClientPackageSource, IDockTryUnpacker, IDockTokenChannel
{
    private const ulong Program = 7;
    private const string LibrarySha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string ListSha = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    private static readonly Uri s_server = new("https://updates.example.com/");
    private static readonly byte[] s_first = Encoding.ASCII.GetBytes(new string('a', 3000));
    private static readonly byte[] s_second = Encoding.ASCII.GetBytes(new string('b', 2000));

    private readonly TemporaryFolder _folder = new();
    private readonly RecordingLog _log = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly FakeUiThread _ui;
    private readonly FakeTimeProvider _time = new();
    private readonly FakeRuntimeHost _host = new() { JitStatus = new JitStatus { State = JitState.Ready, PoolMiB = 512 } };
    private readonly FakeGameSession _session = new() { Process = Program };
    private readonly FakeValveClientCacheCleaner _cleaner = new();
    private readonly FakePrefixInstaller _prefixes;
    private readonly List<string> _calls = [];
    private readonly FakeSecureItemStore _items = new();
    private readonly SecureTokenStore _signIns;
    private readonly DockTry _try;
    private byte[] _served = s_second;
    private DockTryUnpacking? _unpacking;
    private readonly LaunchSession _launchSession = new();
    private Func<Task>? _duringUnpacking;

    public DockTryTests()
    {
        _ui = new FakeUiThread(_dispatcher);
        _prefixes = new FakePrefixInstaller { Root = Path.Combine(_folder.Path, "prefixes") };
        _signIns = new SecureTokenStore(_items, _log);
        _cleaner.OnCall = () => _calls.Add("CleanCache");
        _try = Create(DockTryCandidate.Create(s_server, "1700000000", [Pin("one.zip", s_first), Pin("two.zip", s_second)]));
    }

    private string ClientFolder => Path.Combine(_prefixes.PathOf(DockTry.PrefixName), "drive_c", "Program Files (x86)", "Steam");

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task WithoutACandidateItSaysSoAndOffersNothing()
    {
        var empty = Create(null);

        Assert.Null(empty.Candidate);
        Assert.Equal("No candidate build is set in this test build, so there is nothing to try.", empty.Status);
        Assert.Empty(empty.StartLabel);
        Assert.False(empty.CanStart);
        await empty.StartAsync();

        Assert.Empty(_calls);
        Assert.Empty(_session.Calls);
        Assert.Empty(empty.Record);
    }

    // The candidate of DockTryBuild, if one is set, and always a made-up one, so that the rules are looked at
    // in either state of that file. Half a candidate, a version or packages alone, throws here.
    [Fact]
    public void TheSetCandidateKeepsEveryRuleOfTheShippedPins()
    {
        var shipped = ClientPins.LoadShipped();
        Assert.True(shipped.IsLoaded, shipped.Problem);
        var server = shipped.Table!.UpdateServer;
        var madeUp = DockTryCandidate.Create(server, "1700000000", [Pin("made_up.zip." + new string('a', 40), s_first)]);

        foreach (var candidate in new[] { madeUp, DockTryBuild.Candidate(server) }.OfType<DockTryCandidate>())
        {
            // The strict reader of the shipped table takes the same values. The two that nobody knows before the
            // first unpacking are made up here.
            var packages = candidate.Build.Packages.Select(package =>
                $$"""{ "file": "{{package.File}}", "size": {{package.Size}}, "sha256": "{{package.Sha256}}" }""");
            var read = ClientPinReader.Read(Encoding.UTF8.GetBytes($$"""
                {
                  "schema": 1,
                  "updateServer": "{{server.OriginalString}}",
                  "builds": [
                    {
                      "id": "{{candidate.Build.Id}}",
                      "packages": [ {{string.Join(", ", packages)}} ],
                      "library": { "file": "steamclient64.dll", "size": 1, "sha256": "{{LibrarySha}}" },
                      "unpackedListSha256": "{{ListSha}}"
                    }
                  ]
                }
                """));
            Assert.True(read.IsLoaded, read.Problem);
            Assert.Equal(candidate.Build.Packages, Assert.Single(read.Table!.Builds).Packages);

            // The forms of section 2.4 of the design: the version is a number, and a package is the plain zip.
            Assert.Matches("^[1-9][0-9]{0,19}$", candidate.Build.Id);
            Assert.All(candidate.Build.Packages, package => Assert.Matches(@"^[a-z0-9_]+\.zip\.[0-9a-fA-F]{40}$", package.File));
            Assert.True(candidate.Build.IsCandidate);
            Assert.Same(candidate.Build, Assert.Single(candidate.Table.Builds));

            // The page offers its first round alone, and nothing is asked for before a tap.
            var run = Create(candidate);
            Assert.StartsWith("Download ", run.StartLabel, StringComparison.Ordinal);
            Assert.True(run.CanStart);
            Assert.False(run.IsSecondRoundOffered);
            Assert.False(run.CanStartSecondRound);
            Assert.Empty(run.SecondRoundLabel);
            Assert.Empty(_calls);
        }
    }

    [Fact]
    public async Task OneTapGoesFromTheDownloadToTheCleanupAndNamesEveryFact()
    {
        Assert.Equal("Download 5.0 KB and run the first try", _try.StartLabel);
        _session.DuringLaunch = () =>
        {
            Assert.Equal(["get one.zip", "get two.zip", "Unpack", "ClearToken"], _calls);
            Write("ssfn1234567890");
            Write("userdata/12345678/config/localconfig.vdf");
            Write("logs/bootstrap_log.txt");
            Footprint(2_000);
            _time.Advance(TimeSpan.FromSeconds(2));
            Footprint(1_100);
            Print("dock-try: version 1", "dock-try: step arguments", "dock-try: object given", "dock-try: exit 81");
            Exit(81);
        };

        await FinishAsync(_try.StartAsync);

        Assert.Equal(["get one.zip", "get two.zip", "Unpack", "ClearToken", "CleanCache"], _calls);
        Assert.Equal(["Start", "Launch", "Stop"], _session.Calls);
        Assert.Equal(["prefix " + _prefixes.PathOf("dock-try")], _cleaner.Calls);
        Assert.Equal(["dock-try"], _prefixes.Installed);
        Assert.True(_try.SessionUsed);
        Assert.False(_try.CanStart);
        Assert.StartsWith("The library loaded and gave a client object, and the call that ends the client came back. The report has its answer (close-byte).", _try.Status, StringComparison.Ordinal);
        Assert.EndsWith("The downloaded packages are kept.", _try.Status, StringComparison.Ordinal);
        Assert.Equal(
            $"""
            Candidate: 1700000000
            Package one.zip: matches
            Package two.zip: matches
            Library: from two.zip, 1234 bytes
            Library SHA-256: {LibrarySha}
            SHA-256 of the list of unpacked files: {ListSha}
            Result: The library loaded and gave a client object, and the call that ends the client came back. The report has its answer (close-byte).
            Exit code: 81
            Exit code in the report: 81, the same as that of the process.
            Times: download 0.0 s, unpacking 0.0 s, session start 0.0 s, program 2.0 s
            Footprint: 1024 MiB before, 2000 MiB at the peak of four readings a second, 1100 MiB after
            Memory limit: 6144 MiB
            JIT pool: 512 MiB granted; the host does not report how much of it is used
            Report of the program: 4 lines
            - steps: arguments
            - library-size: not reported
            - library-sha256: not reported
            - export-x1: not reported
            - export-x2: not reported
            - export-x3: not reported
            - object: given
            - failure-code: not reported
            - guard: not reported
            - close-byte: not reported
            - time-library: not reported
            - time-exports: not reported
            - time-object: not reported
            - time-close: not reported
            - time-wait: not reported
            - threads-before: not reported
            - threads-after: not reported
            - modules: not reported
            Other lines that the program wrote: 0 (counted only, kept nowhere)
            What Wine's loader said: nothing
            Files in the client folder that were not unpacked, before the cleanup:
            - logs/bootstrap_log.txt
            - ssfn<digits 1>
            - userdata/<id 1>/<id 2>/localconfig.vdf

            """.ReplaceLineEndings("\n"),
            _try.Record);
    }

    [Fact]
    public async Task TheProgramGetsTheTryArgumentsAndNothingElse()
    {
        _session.DuringLaunch = () => Exit(81);

        await FinishAsync(_try.StartAsync);

        var config = _session.Config!;
        Assert.Equal("dockhost.exe", config.Program);
        Assert.Equal(
            ["--try", "--client", @"C:\Program Files (x86)\Steam", "--library", "1234:" + LibrarySha], config.Arguments);
        Assert.True(config.CapturesOutput);
        Assert.Equal(ProgramRole.DockHost, config.Role);
        Assert.Equal(["LANG", "LC_ALL", "WINEDEBUG"], config.Environment.Select(pair => pair.Key));
        Assert.Contains(new("LANG", "en_US.UTF-8"), config.Environment);
        Assert.Equal("warn+module,trace+loaddll", config.Environment.Single(pair => pair.Key == "WINEDEBUG").Value);
        Assert.Equal(_prefixes.PathOf("dock-try"), _session.PrefixFolder);

        // No title can have this prefix.
        Assert.False(TitleId.TryParse(DockTry.PrefixName, out _));
        Assert.NotEqual(PrefixNames.Shared, DockTry.PrefixName);
    }

    // Over the real adapter, since that is what writes the host's lines to the app's log and hands them to
    // the Console page and the run's record. Also after a stop that failed, when the program can go on.
    [Theory]
    [InlineData(null)]
    [InlineData("System")]
    public async Task NothingThatTheProgramWritesReachesTheLogAListenerOrAFile(string? stopFailure)
    {
        const string Private = "robin-was-here";
        var native = new FakeNativeHost
        {
            Version = new HostAbiVersion(1, 10),
            JitStatus = new JitStatus { State = JitState.Ready, PoolMiB = 512 },
        };
        var host = new NativeRuntimeHost(native, native.Version, _dispatcher, _log, logCaptured: true);
        host.Attach();
        List<string> heard = [];
        host.LinesReceived += (_, lines) => heard.AddRange(lines.Select(line => line.Text));
        var run = Create(_try.Candidate, host);
        _session.StopFailure = stopFailure;
        void write(HostLineSource source, string text, bool continues = false) =>
            native.LogHandler!(new HostLogEntry(LogLevel.Information, 1, text, source, Program, continues));
        _session.DuringLaunch = () =>
        {
            write(HostLineSource.GuestOutput, Private);
            write(HostLineSource.GuestOutput, "dock-try: version 1");
            write(HostLineSource.GuestOutput, "dock-try: step object" + Private);
            write(HostLineSource.GuestOutput, "dock-try: step library");
            write(HostLineSource.GuestErrors, Private);
            write(HostLineSource.GuestOutput, new string('x', 511));
            write(HostLineSource.GuestOutput, Private, continues: true);
            native.EventHandler!(new HostEventInfo(SessionEvents.ProcessExited, -1073741819, Program, 0));
        };

        await FinishAsync(run.StartAsync);
        write(HostLineSource.GuestOutput, Private);
        _dispatcher.RunPending();

        Assert.Contains("Exit code: 0xC0000005\nExit code in the report: none\n", run.Record, StringComparison.Ordinal);
        Assert.Contains(
            "Report of the program: 2 lines\nThe program was ended before it finished. Last step: library. A line of the report was damaged or lost, so the last step is uncertain.\n", run.Record, StringComparison.Ordinal);
        Assert.Contains("Other lines that the program wrote: 4 (counted only, kept nowhere)\nDamaged lines of the report among them: 1. A step, a call or a fact can be lost there.\n", run.Record, StringComparison.Ordinal);
        Assert.Empty(heard);
        Assert.DoesNotContain(Private, run.Record + run.Status, StringComparison.Ordinal);
        Assert.DoesNotContain(
            _log.Lines, line => line.Message.Contains(Private, StringComparison.Ordinal) || line.Message.Contains("dock-try: ", StringComparison.Ordinal));
        Assert.DoesNotContain(
            Directory.EnumerateFiles(_folder.Path, "*", SearchOption.AllDirectories),
            file => File.ReadAllText(file).Contains(Private, StringComparison.Ordinal));
    }

    [Fact]
    public void PaneportCoreHoldsNoArgumentOfTheTry()
    {
        // Of the shipped assemblies this project reaches only this one. The iOS head and the test flavor
        // compile only in CI, and the arguments stand in tests/device. String literals are UTF-16 in an assembly's user string heap.
        var core = File.ReadAllBytes(typeof(DockTry).Assembly.Location);
        var client = new DockTryClient("two.zip", 1234, LibrarySha, ListSha, []);

        Assert.True(core.AsSpan().IndexOf(Encoding.Unicode.GetBytes("--client")) >= 0);
        Assert.All(
            DockTryBuild.Arguments(client).Concat(DockTryBuild.SecondRoundArguments(_try.Candidate!.Build, client))
                .Where(argument => argument.StartsWith("--", StringComparison.Ordinal) && argument != "--client")
                .Concat(["--try", "--second-round", "--library", "--build"]),
            argument => Assert.True(core.AsSpan().IndexOf(Encoding.Unicode.GetBytes(argument)) < 0, argument));
    }

    [Fact]
    public async Task APackageThatDoesNotMatchStopsBeforeAnythingIsUnpacked()
    {
        _served = Encoding.ASCII.GetBytes(new string('x', 2000));

        await FinishAsync(_try.StartAsync);

        Assert.Equal(["get one.zip", "get two.zip"], _calls);
        Assert.Empty(_prefixes.Installed);
        Assert.Empty(_session.Calls);
        Assert.Contains("Package one.zip: matches\nPackage two.zip: ", _try.Record, StringComparison.Ordinal);
        Assert.DoesNotContain("two.zip: matches", _try.Record, StringComparison.Ordinal);

        // The session is still there, so the next tap goes on with the package that is missing.
        Assert.True(_try.CanStart);
        Assert.Equal("Download 2.0 KB and run the first try", _try.StartLabel);
        _served = s_second;
        _calls.Clear();
        _session.DuringLaunch = () => Exit(81);
        await FinishAsync(_try.StartAsync);
        Assert.Equal("get two.zip", _calls[0]);
        Assert.True(_try.SessionUsed);
        Assert.Equal("Run the first try (the packages are on this iPhone)", _try.StartLabel);
    }

    [Fact]
    public async Task AClientThatCannotBeUnpackedStartsNoSession()
    {
        _unpacking = new DockTryUnpacking(null, "The packages do not hold what they should.") { Details = ["Entries: 2", "- not allowed, in two.zip: x"] };

        await FinishAsync(_try.StartAsync);

        Assert.Equal("The packages do not hold what they should.", _try.Status);
        Assert.Contains(
            "Entries: 2\n- not allowed, in two.zip: x\nResult: The packages do not hold what they should.\n", _try.Record, StringComparison.Ordinal);
        Assert.Empty(_session.Calls);
        Assert.True(_try.CanStart);
    }

    [Fact]
    public async Task ASavedSignInStartsNothingAndSigningOutNeedsARelaunch()
    {
        await SaveSignInAsync(new SecureTokenStore(_items, _log));

        await FinishAsync(_try.StartAsync);

        // The app itself had not read it yet: the try's own look finds it.
        Assert.Equal(
            "This test runs without a Steam sign-in. Sign out of Steam in Settings, close Paneport and open it again.",
            _try.Status);
        AssertNothingStarted();

        await _signIns.DeleteAsync(TestContext.Current.CancellationToken);
        await FinishAsync(_try.StartAsync);

        Assert.Equal("Close Paneport and open it again, then start this test first.", _try.Status);
        AssertNothingStarted();
    }

    [Fact]
    public async Task ASignInThatOnlyBeganInThisRunNeedsARelaunch()
    {
        Assert.True(_signIns.TryBeginSignIn());

        await FinishAsync(_try.StartAsync);

        Assert.Equal("Close Paneport and open it again, then start this test first.", _try.Status);
        AssertNothingStarted();
    }

    [Fact]
    public async Task ATokenThatAppearsDuringTheUnpackingStopsTheTryBeforeTheSession()
    {
        _duringUnpacking = () => SaveSignInAsync(_signIns);

        await FinishAsync(_try.StartAsync);

        Assert.StartsWith("This test runs without a Steam sign-in.", _try.Status, StringComparison.Ordinal);
        Assert.Empty(_session.Calls);
        Assert.True(File.Exists(Path.Combine(_folder.Path, "Library", "Application Support", "Paneport", "runtime", "steam-client", "1700000000", "one.zip")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("System")]
    public async Task NoSignInCanBeginUntilTheSessionHasStopped(string? stopFailure)
    {
        _session.StopFailure = stopFailure;
        _session.DuringLaunch = () =>
        {
            Assert.False(_signIns.TryBeginSignIn());
            Exit(81);
        };

        await FinishAsync(_try.StartAsync);

        Assert.False(_signIns.HadSecret);
        Assert.Equal(stopFailure is null, _signIns.TryBeginSignIn());
    }

    [Fact]
    public async Task WithoutJitOrWithTheSessionTakenNothingIsDownloaded()
    {
        _host.JitStatus = new JitStatus { State = JitState.DebuggerAttached };
        await FinishAsync(_try.StartAsync);
        Assert.Equal("Enable JIT first, then start the try again.", _try.Status);

        // The page says so as soon as the game takes the session, not only after a tap.
        Assert.True(_launchSession.TryHold(SessionUser.Game));
        Assert.StartsWith("This launch's one Windows session belongs to a game or to another test.", _try.Status, StringComparison.Ordinal);
        Assert.False(_try.CanStart);
        await FinishAsync(_try.StartAsync);

        Assert.Empty(_calls);
        Assert.Empty(_session.Calls);

        // A game that was refused gives it back.
        _launchSession.Release(SessionUser.Game);
        Assert.True(_try.CanStart);
        Assert.Empty(_try.Status);
    }

    [Fact]
    public async Task TheTryHasTheSessionFromTheTapAndKeepsItOnceItStartedOne()
    {
        _duringUnpacking = () =>
        {
            Assert.Equal((SessionUser.FirstTry, false), (_launchSession.Holder, _launchSession.IsUsed));
            throw new IOException("The test fails the unpacking.");
        };
        await FinishAsync(_try.StartAsync);
        Assert.Null(_launchSession.Holder);

        _duringUnpacking = null;
        _session.DuringLaunch = () => Exit(81);
        await FinishAsync(_try.StartAsync);
        Assert.Equal((SessionUser.FirstTry, true), (_launchSession.Holder, _launchSession.IsUsed));
    }

    // Whatever fails once the session started, the session is stopped and cleaned, and while it may still
    // run no sign-in can begin.
    [Theory]
    [InlineData("Trying the library.", null)]
    [InlineData("Trying the library.", "System")]
    [InlineData("Stopping the Windows session.", null)]
    public async Task AnyFaultAfterTheStartStillStopsTheSession(string failsAt, string? stopFailure)
    {
        _session.StopFailure = stopFailure;
        _session.DuringLaunch = () => Exit(81);
        _try.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(DockTry.Status) && _try.Status == failsAt)
            {
                throw new InvalidOperationException("The test fails the page.");
            }
        };

        await FinishAsync(_try.StartAsync);

        Assert.Equal("Start", _session.Calls[0]);
        Assert.Equal("Stop", _session.Calls[^1]);
        Assert.True(_try.SessionUsed);
        Assert.False(_try.IsRunning);
        Assert.Equal(stopFailure is null, _calls.Contains("CleanCache"));
        Assert.Equal(stopFailure is null, _signIns.TryBeginSignIn());
    }

    [Theory]
    [InlineData("SessionExists", true)]
    [InlineData("System", true)]
    [InlineData("JitNotReady", false)]
    [InlineData("InvalidArgument", false)]
    public async Task ASessionThatDoesNotStartSaysWhetherARelaunchIsNeeded(string status, bool used)
    {
        _session.StartFailure = status;

        await FinishAsync(_try.StartAsync);

        Assert.Equal(["Start"], _session.Calls);
        Assert.Equal(used, _try.SessionUsed);
        Assert.StartsWith($"The Windows session could not start ({status}).", _try.Status, StringComparison.Ordinal);
        Assert.Equal(used, _try.Status.Contains("close Paneport", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AProgramThatDoesNotStartStillStopsAndCleansTheSession()
    {
        _session.LaunchFailure = "System";

        await FinishAsync(_try.StartAsync);

        Assert.Equal(["Start", "Launch", "Stop"], _session.Calls);
        Assert.Equal("CleanCache", _calls[^1]);
        Assert.Contains("Result: The program could not start (System).\nExit code: none\n", _try.Record, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASessionThatDoesNotStopIsNeitherListedNorCleaned()
    {
        _session.DuringLaunch = () => Exit(81);
        _session.StopFailure = "System";

        await FinishAsync(_try.StartAsync);

        Assert.DoesNotContain("CleanCache", _calls);
        Assert.DoesNotContain("Files in the client folder", _try.Record, StringComparison.Ordinal);
        Assert.Contains("Close Paneport now.", _try.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StopEndsATryWhoseProgramHangs()
    {
        var run = _ui.Begin(_try.StartAsync);
        RunUntil(() => _try.Status == "Trying the library.");
        Assert.True(_try.IsRunning);
        Assert.False(_try.CanStart);

        _try.Stop();
        await FinishAsync(() => run);

        Assert.Equal(["Start", "Launch", "Stop"], _session.Calls);
        Assert.Equal("CleanCache", _calls[^1]);
        Assert.Contains("Result: The try was stopped.\nExit code: none\n", _try.Record, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASessionThatEndsWithoutACodeSaysSo()
    {
        _session.DuringLaunch = () => _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, -5, 0, 0));

        await FinishAsync(_try.StartAsync);

        Assert.StartsWith("The Windows session ended with status -5, and the program reported no exit code.", _try.Status, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(82, "The library did not finish the steps of the try in time.")]
    [InlineData(66, "The library is not in the client folder, or it cannot be read.")]
    [InlineData(67, "The library is not the file that was unpacked, or no record fits it.")]
    [InlineData(68, "Windows' loader refused the library.")]
    [InlineData(69, "The library lacks a name, gave no client object, or gave one that does not look as the record says. No call was made on an object. The report says which (export-x1 to export-x3, object, guard).")]
    [InlineData(78, "Loading the library did not end in time.")]
    [InlineData(0, "The program stopped unexpectedly (exit code 0).")]
    [InlineData(-1073741819, "The program stopped unexpectedly (exit code 0xC0000005).")]
    public void EachExitCodeHasOneSentence(long code, string text) => Assert.Equal(text, DockTryTexts.DescribeExit(code));

    [Theory]
    [InlineData("ssfn123a456", "ssfn<digits 1>a<digits 2>")]
    [InlineData("userdata/42/7/list.txt", "userdata/<id 1>/<id 2>/<name 1>.txt")]
    [InlineData("config/avatarcache/76561190000000000.png", "config/avatarcache/<id 1>.png")]
    [InlineData("config/coplay_76561190000000000.vdf", "config/coplay_<id 1>.vdf")]
    [InlineData("avatarcache/76561190000000000_full.png", "avatarcache/<id 1>_full.png")]
    [InlineData("UserGameStats_12345678_480.bin", "UserGameStats_<id 1>_480.bin")]
    [InlineData("package/build.123", "package/build.123")]
    public void ANameThatCouldTellAnAccountOrAMachineIsMaskedByTheMaskOfThePrefixLists(string path, string masked)
    {
        var file = Path.Combine([_folder.Path, "client", .. path.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "x");

        Assert.Equal([masked], Leftovers(Path.Combine(_folder.Path, "client")));
    }

    [Fact]
    public void TheListNamesOnlyWhatWasNotUnpackedAndIsBounded()
    {
        var folder = Path.Combine(_folder.Path, "client");
        Assert.Empty(Leftovers(folder));
        Directory.CreateDirectory(Path.Combine(folder, "bin"));
        File.WriteAllText(Path.Combine(folder, "bin", "Known.dll"), "x");
        File.WriteAllText(Path.Combine(folder, "ssfn1"), "x");
        File.WriteAllText(Path.Combine(folder, "ssfn2"), "x");
        Assert.Equal(["ssfn<digits 1>", "ssfn<digits 2>"], Leftovers(folder, "bin/known.dll"));

        for (var index = 0; index < DockTryLeftovers.MaxNames; index++)
        {
            File.WriteAllText(Path.Combine(folder, $"f{index}"), "x");
        }

        var names = Leftovers(folder, "bin/known.dll");
        Assert.Equal(DockTryLeftovers.MaxNames + 1, names.Count);
        Assert.Equal("and 2 more", names[^1]);
    }

    // A package can bring a file into a folder in which the client keeps what belongs to an account.
    [Fact]
    public void AfterASignInAnAccountsFolderIsNamedAloneAlsoWhenAPackageBroughtIt()
    {
        var folder = Path.Combine(_folder.Path, "client");
        foreach (var file in new[] { "bin/known.dll", "bin/new.txt", "Config/known.vdf", "Config/made-up.vdf", "Config/avatars/made-up.png", "logs/made-up.txt" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, file))!);
            File.WriteAllText(Path.Combine(folder, file), "x");
        }

        Assert.Equal(
            ["Config/: present", "logs/: present", "bin/new.txt"],
            DockTryLeftovers.Find(
                folder, ["bin/known.dll", "Config/known.vdf"], new PersonalDataRedactor([]), PrefixKnownNames.None, hidesNewFolders: true));
    }

    [Theory]
    [InlineData("", "one.zip", LibrarySha)]
    [InlineData("1", "../one.zip", LibrarySha)]
    [InlineData("1", "one.zip", "AAAA")]
    public void ACandidateKeepsTheRulesOfThePins(string version, string file, string hash) =>
        Assert.ThrowsAny<ArgumentException>(() => DockTryCandidate.Create(s_server, version, [new ClientPackagePin(file, 5, hash)]));

    [Fact]
    public void ACandidateNeedsPackagesWithoutADoubleName()
    {
        Assert.ThrowsAny<ArgumentException>(() => DockTryCandidate.Create(s_server, "1", []));
        Assert.ThrowsAny<ArgumentException>(
            () => DockTryCandidate.Create(s_server, "1", [Pin("one.zip", s_first), Pin("ONE.zip", s_first)]));
    }

    [Fact]
    public async Task ThePagesButtonsFollowTheTry()
    {
        var page = new DockTryViewModel(_try, _log);
        Assert.True(page.StartCommand.CanExecute(null));
        Assert.False(page.StopCommand.CanExecute(null));

        var run = _ui.Begin(() => page.StartCommand.ExecuteAsync(null));
        RunUntil(() => _try.Status == "Trying the library.");
        Assert.False(page.StartCommand.CanExecute(null));
        Assert.True(page.StopCommand.CanExecute(null));

        page.StopCommand.Execute(null);
        await FinishAsync(() => run);
        Assert.False(page.StartCommand.CanExecute(null));
        Assert.False(page.StopCommand.CanExecute(null));
    }

    Task<Stream> IClientPackageSource.OpenAsync(Uri address, CancellationToken cancellationToken)
    {
        var name = address.Segments[^1];
        _calls.Add("get " + name);
        return Task.FromResult<Stream>(new MemoryStream(name == "one.zip" ? s_first : _served, writable: false));
    }

    async Task<DockTryUnpacking> IDockTryUnpacker.UnpackAsync(ClientBuildPin build, string prefixFolder, CancellationToken cancellationToken)
    {
        _calls.Add("Unpack");
        Write("steamclient64.dll");
        if (_duringUnpacking is { } during)
        {
            await during();
        }

        return _unpacking
            ?? new DockTryUnpacking(new DockTryClient("two.zip", 1234, LibrarySha, ListSha, ["steamclient64.dll"]));
    }

    bool IDockTokenChannel.SetToken(ReadOnlyMemory<byte> token) => throw new InvalidOperationException("The try never sets a token.");

    void IDockTokenChannel.Clear() => _calls.Add("ClearToken");

    private static ClientPackagePin Pin(string file, byte[] bytes) =>
        new(file, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)));

    private DockTry Create(DockTryCandidate? candidate, IRuntimeHost? host = null) => new(candidate, new DockTryParts
    {
        Host = host ?? _host,
        Jit = new JitFlow(host ?? _host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, _log),
        Prefixes = _prefixes,
        Session = _session,
        ValveCache = _cleaner,
        Tokens = this,
        SignIns = _signIns,
        Unpacker = this,
        PackageSource = this,
        PackageFiles = new PhysicalClientPackageFiles(),
        ContainerRoot = _folder.Path,
        HostFolder = Path.Combine(_folder.Path, "bundle", "dockhost"),
        ShaderCacheRoot = Path.Combine(_folder.Path, "shaders"),
        Arguments = DockTryBuild.Arguments,
        SecondRoundArguments = DockTryBuild.SecondRoundArguments,
        SecondRoundPrefix = new DockRoundPrefix(_prefixes, Path.Combine(_folder.Path, "shaders"), _log),
        ThirdRoundArguments = DockTryBuild.ThirdRoundArguments,
        ThirdRoundPrefix = new DockRoundPrefix(_prefixes, Path.Combine(_folder.Path, "shaders"), _log, DockRoundPrefix.ThirdName),
        Handoff = new NoDockSteamHandoff(),
        Steam = null,
        KnownApp = null,
        Redactor = new PersonalDataRedactor([]),
        DeviceNames = [],
        LaunchSession = _launchSession,
        Dispatcher = _dispatcher,
        Time = _time,
        Log = _log,
    });

    private static Task SaveSignInAsync(SecureTokenStore store) => store.WriteAsync(
        new SavedSignIn("made-up", new Secret("made-up-token")), TestContext.Current.CancellationToken);

    private void AssertNothingStarted()
    {
        Assert.Empty(_calls);
        Assert.Empty(_prefixes.Installed);
        Assert.Empty(_session.Calls);
        Assert.False(_try.SessionUsed);
    }

    private void Write(string name)
    {
        var path = Path.Combine(ClientFolder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "made up");
    }

    private void Footprint(ulong mebibytes) => _host.Budget = new MemoryBudget(
        _host.Budget.LimitBytes, _host.Budget.AvailableBytes, mebibytes * FakeRuntimeHost.BytesPerMegabyte, gameModeLevelReached: false);

    private static IReadOnlyList<string> Leftovers(string folder, params string[] unpacked) =>
        DockTryLeftovers.Find(folder, unpacked, new PersonalDataRedactor([]), PrefixKnownNames.None);

    private void Print(params string[] lines)
    {
        foreach (var line in lines)
        {
            _host.ProgramLines!(new HostLogEntry(LogLevel.Information, 1, line, HostLineSource.GuestOutput, Program));
        }
    }

    private void Exit(long code) => _host.Raise(new HostEventInfo(SessionEvents.ProcessExited, code, Program, 0));

    // Runs the UI thread until the work has ended. The task that comes back has completed, so an await of
    // it does not leave the test's thread.
    private Task FinishAsync(Func<Task> start)
    {
        var run = _ui.Begin(start);
        RunUntil(() => run.IsCompleted);
        return run;
    }

    private void RunUntil(Func<bool> condition) => _ui.RunUntil(condition, TestContext.Current.CancellationToken);
}
