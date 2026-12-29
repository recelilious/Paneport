// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using System.Text;
using Paneport.Core.Compat;
using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.Security;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;
using Paneport.Core.Tests.Compat;
using Paneport.DeviceTest;
using Paneport.Tests.Fakes;

namespace Paneport.Core.Tests.Dock;

// Not a test: a made-up iPhone for the rounds of the first try. Its files and its saved sign-in
// stay from one launch of the app to the next, and everything else is new in each launch, as the
// app has one session in a launch. No test opens a network connection, and the account is made up.
internal sealed class DockRoundWorkspace : IDisposable, IClientPackageSource, IDockTryUnpacker, IDockTokenChannel,
    IDockSteamHandoff, IDockKnownApp
{
    public const ulong Program = 7;
    public const string Version = "1700000000";

    // Values that a test looks for in everything that is written.
    public const string AccountName = "made-up-walrus";
    public const string SignInSecret = "made-up-91f2c7-value";

    // A whole report of a first round that went through.
    public static readonly IReadOnlyList<string> FirstRoundReport =
    [
        "dock-try: version 1", "dock-try: step arguments", "dock-try: step library", "dock-try: threads-before 3",
        "dock-try: time-library 12", "dock-try: library-size 1234", "dock-try: library-sha256 " + new string('a', 64),
        "dock-try: step exports", "dock-try: export-x1 found", "dock-try: export-x2 found", "dock-try: export-x3 found",
        "dock-try: time-exports 0", "dock-try: step object", "dock-try: object given", "dock-try: failure-code 0",
        "dock-try: time-object 1", "dock-try: step close", "dock-try: guard passed", "dock-try: close-byte 1",
        "dock-try: time-close 1", "dock-try: step wait", "dock-try: time-wait 5000", "dock-try: threads-after 4",
        "dock-try: modules 1", "dock-try: module steamclient64.dll", "dock-try: exit 81",
    ];

    private static readonly Uri s_server = new("https://updates.example.com/");
    private static readonly byte[] s_first = Encoding.ASCII.GetBytes(new string('a', 3000));
    private static readonly byte[] s_second = Encoding.ASCII.GetBytes(new string('b', 2000));

    private readonly TemporaryFolder _folder = new();
    private readonly FakePrefixInstaller _installer;

    public DockRoundWorkspace(string? candidate = Version)
    {
        _installer = new FakePrefixInstaller { Root = Path.Combine(_folder.Path, "prefixes") };
        SetCandidate(candidate);
        Launch();
    }

    public string Root => _folder.Path;

    public string PrefixesRoot => _installer.Root;

    public string Prefix => _installer.PathOf(DockRoundPrefix.Name);

    public string ClientFolder => Path.Combine(Prefix, "drive_c", "Program Files (x86)", "Steam");

    public string PassFile => Path.Combine(Root, "Library", "Application Support", "Paneport", "runtime", "dock-try", "first-round.txt");

    public string SecondPassFile => Path.Combine(Path.GetDirectoryName(PassFile)!, "second-round.txt");

    public string PackageFile(string name) =>
        Path.Combine(Root, "Library", "Application Support", "Paneport", "runtime", "steam-client", Version, name);

    public DockTryCandidate? Candidate { get; private set; }

    // What the unpacking gives, whichever round asks.
    public DockTryUnpacking Unpacking { get; set; } =
        new(new DockTryClient("two.zip", 1234, new string('a', 64), new string('b', 64), ["steamclient64.dll"]));

    // Runs while the client is unpacked, after its files were written.
    public Func<Task>? DuringUnpacking { get; set; }

    // Every call of the last launch, over all fakes, in their order.
    public List<string> Calls { get; } = [];

    public IReadOnlyList<string> Prefixes => _installer.Installed;

    // What follows is that of the last launch.
    public DockTry Try { get; private set; } = null!;

    public FakeUiDispatcher Dispatcher { get; private set; } = null!;

    public FakeUiThread Ui { get; private set; } = null!;

    public FakeTimeProvider Time { get; private set; } = null!;

    public RecordingLog Log { get; } = new();

    public FakeRuntimeHost Host { get; private set; } = null!;

    public FakeGameSession Session { get; private set; } = null!;

    public LaunchSession LaunchSession { get; private set; } = null!;

    public FakeSecureItemStore Items { get; } = new();

    public SecureTokenStore SignIns { get; private set; } = null!;

    public FakeValveClientCacheCleaner Cleaner { get; private set; } = null!;

    // What follows is for the third round. The step is that of the next launch's package.
    public DockThirdRoundStep Step { get; set; }

    public FakeSteamService Steam { get; private set; } = null!;

    public DockKnownApp Known { get; set; } = new(true, true);

    public DockTokenHandover Handover { get; set; } = DockTokenHandover.HandedOver;

    // Runs while Paneport signs off, and while its sign-in is handed over.
    public Action? DuringSignOff { get; set; }

    public Action? DuringHandover { get; set; }

    // What the service's status is after the lease ended.
    public SteamSessionStatus StatusAfterTheLease { get; set; } = SignedOn;

    public bool HasLease { get; private set; }

    public bool HostHasToken { get; private set; }

    public static SteamSessionStatus SignedOn => SteamSessionStatus.Initial with { State = SteamSessionState.LoggedOn, SignInSaved = true };

    // The account signs in to Paneport, which its later launches find.
    public Task SignInAsync(CancellationToken cancellationToken) =>
        new SecureTokenStore(Items, Log).WriteAsync(new SavedSignIn(AccountName, new Secret(SignInSecret)), cancellationToken);

    // A candidate with Valve's names and sizes that no test downloads.
    public void SetCandidate(params (string Name, long Size)[] packages) => Candidate = DockTryCandidate.Create(
        s_server,
        Version,
        [.. packages.Select(package => new ClientPackagePin($"{package.Name}.zip.{new string('c', 40)}", package.Size, new string('d', 64)))]);

    public void SetCandidate(string? version, bool withOtherPackages = false) => Candidate = version is null
        ? null
        : DockTryCandidate.Create(s_server, version, [Pin("one.zip", s_first), Pin(withOtherPackages ? "three.zip" : "two.zip", s_second)]);

    // The app starts again: what lies in memory is gone, and the files stay.
    public DockTry Launch()
    {
        Calls.Clear();
        Dispatcher = new FakeUiDispatcher();
        Ui = new FakeUiThread(Dispatcher);
        Time = new FakeTimeProvider();
        Host = new FakeRuntimeHost { JitStatus = new JitStatus { State = JitState.Ready, PoolMiB = 512 } };
        Session = new FakeGameSession { Process = Program };
        LaunchSession = new LaunchSession();
        SignIns = new SecureTokenStore(Items, Log);
        HasLease = false;
        HostHasToken = false;
        Steam = new FakeSteamService
        {
            Status = Items.Items.Count > 0 ? SignedOn : SteamSessionStatus.Initial with { State = SteamSessionState.SignedOut, SignInSaved = false },
        };
        Cleaner = new FakeValveClientCacheCleaner { OnCall = () => Calls.Add("CleanCache") };
        var shaders = Path.Combine(Root, "shaders");
        Try = new DockTry(Candidate, new DockTryParts
        {
            Host = Host,
            Jit = new JitFlow(Host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, Log),
            Prefixes = _installer,
            Session = Session,
            ValveCache = Cleaner,
            Tokens = this,
            SignIns = SignIns,
            Unpacker = this,
            PackageSource = this,
            PackageFiles = new PhysicalClientPackageFiles(),
            ContainerRoot = Root,
            HostFolder = Path.Combine(Root, "bundle", "dockhost"),
            ShaderCacheRoot = shaders,
            Arguments = DockTryBuild.Arguments,
            SecondRoundArguments = DockTryBuild.SecondRoundArguments,
            SecondRoundPrefix = new DockRoundPrefix(_installer, shaders, Log),
            ThirdRoundStep = Step,
            ThirdRoundArguments = DockTryBuild.ThirdRoundArguments,
            ThirdRoundPrefix = new DockRoundPrefix(_installer, shaders, Log, DockRoundPrefix.ThirdName),
            Handoff = this,
            Steam = Steam,
            KnownApp = this,
            Redactor = new PersonalDataRedactor(["nimbus.bundle"]),
            DeviceNames = ["Nimbus Seven"],
            LaunchSession = LaunchSession,
            Dispatcher = Dispatcher,
            Time = Time,
            Log = Log,
        });
        return Try;
    }

    // Runs a first round that passes, and opens the app again.
    public Task PassFirstRoundAsync(CancellationToken cancellationToken)
    {
        Session.DuringLaunch = () => End(81, FirstRoundReport);
        var run = FinishAsync(Try.StartAsync, cancellationToken);
        Launch();
        return run;
    }

    // Rounds 1 and 2 pass, signed out, then the account signs in, and the app is opened with a
    // package of the step.
    public async Task ReadyForTheThirdRoundAsync(DockThirdRoundStep step, CancellationToken cancellationToken)
    {
        await PassFirstRoundAsync(cancellationToken);
        Session.DuringLaunch = () => End(81, Report("dockhost_second_round"));
        await FinishAsync(Try.StartSecondRoundAsync, cancellationToken);
        await SignInAsync(cancellationToken);
        Step = step;
        Launch();
    }

    // The lines of a case of the harness.
    public static IReadOnlyList<string> Report(string name) => DockGrammar.Outputs(DockGrammar.ReadCase(name).Expected).First();

    // Runs the UI thread until the work has ended. The task that comes back has completed, so an await of
    // it does not leave the test's thread.
    public Task FinishAsync(Func<Task> start, CancellationToken cancellationToken)
    {
        var run = Ui.Begin(start);
        Ui.RunUntil(() => run.IsCompleted, cancellationToken);
        return run;
    }

    // The program writes its lines and ends.
    public void End(long code, IEnumerable<string> lines)
    {
        Print(lines);
        Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, code, Program, 0));
    }

    public void Print(IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            Host.ProgramLines!(new HostLogEntry(LogLevel.Information, 1, line, HostLineSource.GuestOutput, Program));
        }
    }

    public void Write(string file, string content = "made up")
    {
        var path = Path.Combine(ClientFolder, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    public void Dispose() => _folder.Dispose();

    Task<Stream> IClientPackageSource.OpenAsync(Uri address, CancellationToken cancellationToken)
    {
        var name = address.Segments[^1];
        Calls.Add("get " + name);
        return Task.FromResult<Stream>(new MemoryStream(name == "one.zip" ? s_first : s_second, writable: false));
    }

    async Task<DockTryUnpacking> IDockTryUnpacker.UnpackAsync(ClientBuildPin build, string prefixFolder, CancellationToken cancellationToken)
    {
        Calls.Add("Unpack into " + Path.GetFileName(prefixFolder));
        var client = Path.Combine(prefixFolder, "drive_c", "Program Files (x86)", "Steam");
        Directory.CreateDirectory(client);
        await File.WriteAllTextAsync(Path.Combine(client, "steamclient64.dll"), "made up", cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(prefixFolder, "system.reg"), "WINE REGISTRY Version 2\n", cancellationToken);
        if (DuringUnpacking is { } during)
        {
            await during();
        }

        return Unpacking;
    }

    // Only the hand-off sets a token, and only while Paneport is signed off for the third round.
    bool IDockTokenChannel.SetToken(ReadOnlyMemory<byte> token)
    {
        if (!HasLease)
        {
            throw new InvalidOperationException("A token is set without a sign-off.");
        }

        Calls.Add("SetToken");
        HostHasToken = true;
        return true;
    }

    void IDockTokenChannel.Clear()
    {
        Calls.Add("ClearToken");
        HostHasToken = false;
    }

    Task<IAsyncDisposable> IDockSteamHandoff.SignOffForDockAsync(CancellationToken cancellationToken)
    {
        Calls.Add("SignOff");
        DuringSignOff?.Invoke();
        cancellationToken.ThrowIfCancellationRequested();
        HasLease = true;
        Steam.Status = Steam.Status with { State = SteamSessionState.SignedOut };
        return Task.FromResult<IAsyncDisposable>(new Lease(this));
    }

    async Task<DockTokenHandover> IDockSteamHandoff.HandTokenOverAsync(CancellationToken cancellationToken)
    {
        Calls.Add("HandOver");
        if (Handover == DockTokenHandover.HandedOver)
        {
            var saved = await SignIns.ReadAsync(cancellationToken) ?? throw new InvalidOperationException("Nothing is saved.");
            _ = ((IDockTokenChannel)this).SetToken(Encoding.UTF8.GetBytes(saved.AccountName + "\0" + saved.RefreshToken.Reveal()));
        }

        DuringHandover?.Invoke();
        return Handover;
    }

    Task<DockKnownApp> IDockKnownApp.LookAsync(CancellationToken cancellationToken)
    {
        Calls.Add("LookAtTheKnownApp");
        return Task.FromResult(Known);
    }

    private sealed class Lease(DockRoundWorkspace owner) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            ((IDockTokenChannel)owner).Clear();
            owner.Calls.Add("EndLease");
            owner.HasLease = false;
            owner.Steam.Status = owner.StatusAfterTheLease;
            return ValueTask.CompletedTask;
        }
    }

    private static ClientPackagePin Pin(string file, byte[] bytes) =>
        new(file, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)));
}
