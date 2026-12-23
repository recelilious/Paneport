// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Dock;
using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Prefixes;
using Paneport.Core.Security;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Library;
using Paneport.DeviceTest;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Prefixes;

// The device test flavor's page "Prefix files" (docs/design/dock-host.md section 1.8): it follows a Dock
// session of the real launch flow over the fakes of S8.0.1, on a made-up prefix on the disk.
public sealed class PrefixFilesPageTests : IDisposable
{
    private const string Client = "drive_c/Program Files (x86)/Steam";

    private readonly ImportWorkspace _workspace = new();
    private readonly TemporaryFolder _folder = new();
    private readonly FakeRuntimeHost _host = new() { JitStatus = new JitStatus { State = JitState.Ready } };
    private readonly FakeGameSession _session = new() { Process = 7 };
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly FakeValveClientCacheCleaner _cleaner = new();
    private readonly ManualClock _clock = new();
    private readonly List<string> _shared = [];
    private readonly FakeSecureItemStore _items = new();
    private readonly SecureTokenStore _tokens;
    private readonly EvidenceStore _store;
    private readonly GameSessionController _controller;
    private readonly PrefixFilesViewModel _page;

    public PrefixFilesPageTests()
    {
        var dock = new FakeDock(Path.Combine(_folder.Path, "dock"), _dispatcher, _workspace.Log);
        dock.StorePackage();
        _controller = new GameSessionController(
            _workspace.Compat,
            _workspace.Importer,
            _host,
            new JitFlow(_host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, _workspace.Log),
            new FakePrefixInstaller(),
            _session,
            _session,
            new FakeSettingsStore(),
            Path.Combine(_workspace.Root, "shader-caches"),
            _dispatcher,
            TimeProvider.System,
            _workspace.Log,
            DockTitle(),
            _cleaner,
            dock.Services);

        // The cleanup of the end of a session, on this made-up prefix.
        _cleaner.OnCall = () =>
        {
            if (_session.Calls.Contains("Stop"))
            {
                File.Delete(PathOf(Client + "/ssfn4711"));
            }
        };
        Plant(Client + "/ssfn4711");
        Plant(Client + "/steam.dll");
        Directory.CreateDirectory(Path.Combine(_folder.Path, "prefixes", "shared.staging"));
        _store = new EvidenceStore(Path.Combine(_folder.Path, "caches"), _workspace.Log);
        _tokens = new SecureTokenStore(_items, _workspace.Log);
        _page = NewPage(_controller);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _workspace.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task AnArmedPageTakesBothListsOfASessionWithoutATap()
    {
        _cleaner.Result = new ValveCacheCleanResult(1, 2, 3);
        _page.ArmCommand.Execute(60);
        Assert.StartsWith("Armed. The game's prefix is listed 60 s after its session began", _page.Status, StringComparison.Ordinal);

        await _controller.LaunchAsync(TestEntries.SteamId, Token);
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        _clock.Advance(TimeSpan.FromSeconds(59));
        Assert.Empty(_store.List());
        _clock.Advance(TimeSpan.FromSeconds(1));
        await WaitForAsync(() => _page.Text.Length > 0);

        // The first list is on the disk already, for a game that takes the app down with it.
        var early = File.ReadAllText(Assert.Single(_store.List()));
        Assert.Contains("After the session: no list.", early, StringComparison.Ordinal);
        Assert.Contains("Cleanup: not yet, the session still runs.", early, StringComparison.Ordinal);

        EndSession();
        await _page.Work;

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal("The two lists of the session are written.", _page.Status);
        Assert.Null(_page.Armed);
        var text = File.ReadAllText(Assert.Single(_store.List()));
        Assert.Equal(_page.Text, text);
        Assert.StartsWith(
            $"""
            Read this before you send it.
            {PrefixFileReport.MaskingLimits}
            No Steam sign-in is saved, so the name of a Steam account is not known here and is NOT masked.
            Files of a prefix, by place and name. Only Paneport's own list of the template's files was opened.
            Build: made-up-build
            Prefix: shared
            Session: Dock path, began at 2026-12-13T12:00:00Z, first list asked for 60 s later.
            Cleanup: ran before the second list. Files deleted 1, skipped 2, failed 3.
            During the session: taken at 2026-12-13T12:01:00Z, 2 files and 0 links.
            After the session: taken at 2026-12-13T12:01:00Z, 1 files and 0 links.

            """.ReplaceLineEndings("\n"),
            text,
            StringComparison.Ordinal);
        Assert.Contains("ssfn*: During the session: 1. After the session: 0. Gone, as it must be.", text, StringComparison.Ordinal);

        // The log has counts, never a name.
        Assert.DoesNotContain(_workspace.Log.Lines, line => line.Message.Contains("ssfn", StringComparison.Ordinal));

        // A relaunch shows what the last run wrote.
        var next = NewPage(_controller);
        await next.LoadAsync(Token);
        Assert.Equal(text, next.Text);
        next.ArmCommand.Execute(30);
        Assert.Equal(PrefixFilesViewModel.SessionUsed, next.Status);
    }

    [Fact]
    public async Task ASessionThatEndsBeforeTheTimeHasTheSecondListOnly()
    {
        _page.ArmCommand.Execute(300);
        await _controller.LaunchAsync(TestEntries.SteamId, Token);

        EndSession();
        await _page.Work;

        Assert.Contains("The session ended before 300 s had passed, so there is no list from during it.", _page.Text, StringComparison.Ordinal);
        Assert.Contains("During the session: no list.", _page.Text, StringComparison.Ordinal);
        Assert.Contains("ssfn*: After the session: 0. Not there. Whether it was there during the session is not known.", _page.Text, StringComparison.Ordinal);
    }

    // Also a session that is not the Dock path, whose message says nothing of the failed stop.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASessionThatCannotBeStoppedSaysThatNoCleanupRan(bool dock)
    {
        _session.StopFailure = "SystemFailure";
        _page.ArmCommand.Execute(30);
        await _controller.LaunchAsync(dock ? TestEntries.SteamId : await LocalTitleAsync(), Token);
        _clock.Advance(TimeSpan.FromSeconds(30));

        EndSession();
        await _page.Work;

        Assert.Equal(SessionCleanupState.NotRun, _controller.Cleanup.State);
        Assert.Contains(dock ? "Session: Dock path" : "Session: not the Dock path", _page.Text, StringComparison.Ordinal);
        Assert.Contains("Cleanup: NONE RAN, because the session could not be stopped.", _page.Text, StringComparison.Ordinal);
        Assert.Contains("STILL THERE.", _page.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACleanerThatThrewDoesNotLookLikeOneThatFoundNothing()
    {
        _page.ArmCommand.Execute(30);
        await _controller.LaunchAsync(await LocalTitleAsync(), Token);
        _cleaner.OnCall = null;
        _cleaner.Failure = new InvalidOperationException();

        EndSession();
        await _page.Work;

        Assert.Equal(SessionCleanupState.Threw, _controller.Cleanup.State);
        Assert.Contains("Cleanup: it failed with an exception, so what it deleted is not known.", _page.Text, StringComparison.Ordinal);
    }

    // The stop blocks the UI thread, so what waits for the time goes on after the cleanup.
    [Fact]
    public async Task ATimeThatPassesDuringTheStopGivesNoListFromDuringTheSession()
    {
        _page.ArmCommand.Execute(60);
        await _controller.LaunchAsync(TestEntries.SteamId, Token);
        var clean = _cleaner.OnCall!;
        _cleaner.OnCall = () =>
        {
            clean();
            _clock.Advance(TimeSpan.FromSeconds(60));
        };

        EndSession();
        await _page.Work;

        Assert.Contains("The session was ending when 60 s had passed, so there is no list from during it.", _page.Text, StringComparison.Ordinal);
        Assert.Contains("During the session: no list.", _page.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APageThatIsNotArmedOrWasCancelledTakesNothing()
    {
        Assert.False(_page.CancelCommand.CanExecute(null));
        _page.ArmCommand.Execute(30);
        _page.CancelCommand.Execute(null);
        Assert.Equal(PrefixFilesViewModel.Cancelled, _page.Status);

        await _controller.LaunchAsync(TestEntries.SteamId, Token);
        _clock.Advance(TimeSpan.FromMinutes(10));
        EndSession();
        await _page.Work;

        Assert.Empty(_store.List());
        Assert.Equal(PrefixFilesViewModel.NothingYet, _page.Preview);
    }

    [Fact]
    public async Task ASessionThatDoesNotStartGivesNoList()
    {
        _session.StartFailure = "SessionExists";
        _page.ArmCommand.Execute(30);

        await _controller.LaunchAsync(TestEntries.SteamId, Token);

        Assert.Equal("The session did not start, so no list was taken.", _page.Status);
        Assert.Null(_page.Armed);
        Assert.Empty(_store.List());
    }

    [Fact]
    public async Task APrefixIsListedByHandAndTheTextIsSharedAndKept()
    {
        for (var i = 0; i < PrefixFilesViewModel.ShownLines; i++)
        {
            Plant($"drive_c/windows/f{i}.dll");
        }

        await _page.LoadAsync(Token);
        Assert.Equal(["shared"], _page.Prefixes);
        Assert.False(_page.ShareCommand.CanExecute(null));

        await _page.ListNowCommand.ExecuteAsync("shared");

        Assert.Equal("Listed. Not armed.", _page.Status);
        Assert.Contains("ssfn*: 1 found. STILL THERE, if no session runs.", _page.Text, StringComparison.Ordinal);
        Assert.Matches("\nand [0-9]+ more lines, which the copied or shared text has\\.$", _page.Preview);
        Assert.Equal(PrefixFilesViewModel.ShownLines + 1, _page.Preview.Split('\n').Length);
        await _page.ShareCommand.ExecuteAsync(null);
        Assert.Equal(_store.List(), _shared);

        var first = _page.Text;
        Assert.False(_page.ShowOlderCommand.CanExecute(null));
        _clock.Advance(TimeSpan.FromMinutes(1));
        await _page.ListNowCommand.ExecuteAsync("shared");
        Assert.NotEqual(first, _page.Text);
        await _page.ShowOlderCommand.ExecuteAsync(null);
        Assert.Equal(first, _page.Text);
    }

    // The name is read for each text and masked. It is in no text and no log line, and the read is no
    // secret of a sign-in, which would block the first try of the Dock host.
    [Fact]
    public async Task TheSavedAccountsNameIsReadForTheTextAndMasked()
    {
        await new SecureTokenStore(_items, _workspace.Log).WriteAsync(new SavedSignIn("orchard_fan", new Secret("made-up")), Token);
        Plant(Client + "/logs/for_Orchard-Fan.txt");
        Plant(Client + "/logs/orchard_fan2.txt");

        await _page.ListNowCommand.ExecuteAsync("shared");

        Assert.StartsWith(
            $"{PrefixFileReport.ReadFirst}\n{PrefixFileReport.MaskingLimits}\nThe name of the saved Steam account is masked.\n", _page.Text, StringComparison.Ordinal);
        Assert.Contains(Client + "/logs/<name 1>\n", _page.Text, StringComparison.Ordinal);
        Assert.Contains(Client + "/logs/<name 2>\n", _page.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("orchard", _page.Text + File.ReadAllText(_store.List()[0]), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_workspace.Log.Lines, line => line.Message.Contains("orchard", StringComparison.OrdinalIgnoreCase));
        Assert.False(_tokens.HadSecret);
        Assert.NotNull(await _items.ReadAsync(SecureTokenStore.ItemKey, Token));
    }

    [Fact]
    public async Task ASavedSignInWhoseNameCannotBeReadIsSaidAtTheTop()
    {
        _items.Plant(SecureTokenStore.ItemKey, "{}"u8.ToArray());

        await _page.ListNowCommand.ExecuteAsync("shared");

        Assert.StartsWith(
            $"{PrefixFileReport.ReadFirst}\n{PrefixFileReport.MaskingLimits}\nA Steam sign-in may be saved, but its account name could not be read. It is NOT masked.\n", _page.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABuildWithoutALaunchFlowStillListsByHand()
    {
        var page = NewPage(null);
        page.ArmCommand.Execute(30);

        Assert.Equal(PrefixFilesViewModel.NoLaunchFlow, page.Status);
        await page.ListNowCommand.ExecuteAsync("shared");
        Assert.NotEmpty(page.Text);
    }

    private async Task<TitleId> LocalTitleAsync()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        await _workspace.Importer.DeclareNoCegAsync(id, true, Token);
        return id;
    }

    private static FakeSteamLaunchSource DockTitle()
    {
        // The Dock host stands in for the title's files; the launch flow asks for the folder only.
        var entry = TestEntries.Steam() with
        {
            Executable = new ExecutableSpec { Path = "game.exe" },
            Architecture = TitleArchitecture.X64,
            Drm = new DrmClassification { SteamApi = true, SteamStub = false, SteamAppIdFile = false, Ceg = CegStatus.No },
        };
        var title = new CompatTitle(
            TitleEntryResult.Loaded(entry), TitleEntryResult.Loaded(entry), CompatPrecedence.Merge(TestEntries.SteamId, entry, entry));
        return new FakeSteamLaunchSource
        {
            Preparation = new SteamLaunchPreparation(
                new SteamLaunchDecision(SteamLaunchVerdict.Dock, [SteamLaunchReason.NeedsDockPath]),
                title,
                new SteamInstall(TestEntries.SteamAppId, AppContext.BaseDirectory, "content") { BuildId = 9876 }),
        };
    }

    // The page goes on, on a worker thread, after the clock has moved.
    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var tries = 0; !condition(); tries++)
        {
            Assert.True(tries < 3000, "The page did not go on.");
            await Task.Delay(10, Token);
        }
    }

    private PrefixFilesViewModel NewPage(GameSessionController? controller) => new(
        controller,
        new PrefixFileLister(_clock),
        Path.Combine(_folder.Path, "prefixes"),
        new PersonalDataRedactor([]),
        [],
        _tokens.ReadAccountNameAsync,
        _store,
        path =>
        {
            _shared.Add(path);
            return Task.CompletedTask;
        },
        "made-up-build",
        _clock,
        _workspace.Log);

    private void EndSession()
    {
        _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
        _dispatcher.RunPending();
    }

    private string PathOf(string path) => Path.Combine([_folder.Path, "prefixes", "shared", .. path.Split('/')]);

    private void Plant(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(path))!);
        File.WriteAllText(PathOf(path), "x");
    }
}
