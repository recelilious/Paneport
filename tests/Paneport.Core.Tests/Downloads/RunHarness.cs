// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Core.Steam;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;

namespace Paneport.Core.Tests.Downloads;

// A RunEnvironment made of fakes over a temporary folder, for the tests that run a DownloadRun or a
// RunCommit without a queue or a library. Not a test itself.
internal sealed class RunHarness : IDisposable
{
    public const uint AppId = 4_100_000_100;

    private readonly TemporaryFolder _folder = new();

    public RunHarness()
    {
        Folders = new LibraryFolders(_folder.FileOf("library"), _folder.FileOf("downloads"));
        Steam.Status = new SteamSessionStatus(SteamSessionState.LoggedOn, true, SteamTransport.WebSocket, null);
    }

    public LibraryFolders Folders { get; }

    public FakeContentServer Server { get; } = new();

    public FakeSteamService Steam { get; } = new();

    public ManualClock Clock { get; } = new();

    public RecordingLog Log { get; } = new();

    public RunSink Sink { get; } = new();

    public List<AppManifest> Saved { get; } = [];

    // The free space that the run sees, or null for none.
    public long? Free { get; set; } = long.MaxValue / 2;

    public bool Leftover { get; set; } = true;

    public bool UsedByOther { get; set; }

    public AppManifest? Installed { get; set; }

    public Func<DownloadRecord, CancellationToken, Task<RefreshedDepots?>> Refresh { get; set; } = static (_, _) => Task.FromResult<RefreshedDepots?>(null);

    public Func<CommitStep, CancellationToken, Task>? CommitHook { get; set; }

    // A source to use in place of the fake server, for content that breaks the contract.
    public IDepotContentSource? ContentOverride { get; set; }

    public string Root => _folder.Path;

    public RunEnvironment Env => new()
    {
        Folders = Folders,
        Files = new PhysicalFileSystem(),
        Content = ContentOverride ?? Server,
        Steam = Steam,
        Time = Clock,
        Log = Log,
        FreeBytes = _ => Free,
        MarkBackups = static () => { },
        InstalledOf = _ => Installed,
        SaveAppManifest = (manifest, _) =>
        {
            Saved.Add(manifest);
            return Task.CompletedTask;
        },
        FolderIsLeftover = (_, _) => Leftover,
        FolderUsedByOther = (_, _) => UsedByOther,
        RefreshDepots = Refresh,
        CommitHook = CommitHook,
    };

    public DownloadFolder Download => new(new PhysicalFileSystem(), Folders.DownloadOf(AppId));

    public static DownloadRecord RecordOf(DownloadKind kind, params SyntheticDepot[] depots) => new()
    {
        AppId = AppId,
        Name = "Lantern Test App",
        InstallFolder = "Lantern Test App",
        StartedByUser = true,
        Kind = kind,
        Depots = [.. depots.Select(static depot => new DownloadDepot(depot.Version(AppId), 1))],
    };

    public string InstallFolder => Folders.InstallFolderOf("Lantern Test App");

    public void Dispose() => _folder.Dispose();

    // A sink that records what the run tells and lets the commit begin.
    internal sealed class RunSink : IRunSink
    {
        public long Total { get; private set; }

        public int Commits { get; private set; }

        // Called each time the run says that it is checking and moving files.
        public Action? OnFinishing { get; set; }

        public List<DownloadRecord> Records { get; } = [];

        // What the checks of the files said that they had read back, in order.
        public List<long> ReadBacks { get; } = [];

        void IRunSink.Total(long bytes) => Total = bytes;

        void IRunSink.Written(Func<long> bytes)
        {
        }

        void IRunSink.Fetched(long bytes)
        {
        }

        void IRunSink.Waiting(int change)
        {
        }

        void IRunSink.Finishing() => OnFinishing?.Invoke();

        void IRunSink.ReadBack(long bytes) => ReadBacks.Add(bytes);

        void IRunSink.FetchingAgain()
        {
        }

        bool IRunSink.TryBeginCommit()
        {
            Commits++;
            return true;
        }

        void IRunSink.RecordChanged(DownloadRecord record) => Records.Add(record);
    }
}
