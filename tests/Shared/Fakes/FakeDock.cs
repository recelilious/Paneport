// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using System.Text;
using Paneport.Core.Dock;
using Paneport.Core.Launch;
using Paneport.Core.Security;
using Paneport.Core.Steam;
using Paneport.Core.Storage;

namespace Paneport.Tests.Fakes;

// Everything of the Dock path of a launch that is not the launch flow itself: the client in the prefix,
// the library drive, the sign-off with its lease, the token's channel and the packages. Each call goes
// into one list, so that a test sees the order. The packages are made-up bytes below a temporary folder.
internal sealed class FakeDock : IDockClientPreparer, IDockLibraryDrive, IDockSteamHandoff, IDockTokenChannel, IClientPackageSource
{
    public const string Build = "build-1";
    public const string Package = "client.zip";

    // The kind of a made-up event of the tests: with the seam below, a process with this address belongs
    // to the title.
    public const ulong TitleAddress = 0x7171;

    private static readonly byte[] s_package = Encoding.ASCII.GetBytes(new string('p', 3 * 1024 * 1024));

    private readonly string _root;

    public FakeDock(string root, FakeUiDispatcher dispatcher, RecordingLog log, bool pinned = true)
    {
        _root = root;
        var table = pinned ? Table() : ClientPinTable.Empty;
        var packages = new ClientPackageDownloader(table, this, new PhysicalClientPackageFiles(), root, log);
        var hostFolder = Path.Combine(root, "bundle", "dockhost");
        Directory.CreateDirectory(hostFolder);
        File.WriteAllBytes(Path.Combine(hostFolder, "dockhost.exe"), [0x4D, 0x5A]);
        Services = new DockServices
        {
            Readiness = new DockReadinessCheck(table, packages, Tokens, log),
            Download = new DockClientDownload(table, packages, dispatcher, TimeProvider.System, log),
            Client = this,
            Drive = this,
            Handoff = this,
            Tokens = this,
            HostFolder = hostFolder,
            IsTitleProcess = hostEvent => hostEvent.Address == TitleAddress,
        };
    }

    public DockServices Services { get; }

    public FakeTokenStore Tokens { get; } = new() { SignIn = new SavedSignIn("made-up", new Secret("made-up-token")) };

    // Every call in its order. A launch's session calls can be added by a test.
    public List<string> Calls { get; } = [];

    public List<Uri> Requests { get; } = [];

    public DockClientOutcome Client { get; set; } = DockClientOutcome.Ready;

    public DockTokenHandover Handover { get; set; } = DockTokenHandover.HandedOver;

    // False makes each removal of the drive fail.
    public bool Removes { get; set; } = true;

    // What the call of this name throws.
    public Dictionary<string, Exception> Failures { get; } = new(StringComparer.Ordinal);

    // Runs inside the call of this name, before it returns or fails.
    public Dictionary<string, Action> During { get; } = new(StringComparer.Ordinal);

    // When set, the end of the lease waits for it.
    public TaskCompletionSource? LeaseGate { get; set; }

    // When set, each package waits for it before its first byte.
    public TaskCompletionSource? PackageGate { get; set; }

    public bool LeaseActive { get; private set; }

    public bool HostHasToken { get; private set; }

    public bool HasDrive { get; private set; }

    public static long PackageSize => s_package.Length;

    public string PackagePath =>
        Path.Combine(StorageLayout.PathOf(_root, StorageLayout.Runtime), "steam-client", Build, Package);

    // Puts the package where a download would.
    public void StorePackage()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PackagePath)!);
        File.WriteAllBytes(PackagePath, s_package);
    }

    public Task<DockClientOutcome> PrepareAsync(string buildId, string prefixFolder, CancellationToken cancellationToken)
    {
        Record("Client");
        return Task.FromResult(Client);
    }

    public void RemoveAll() => Record("RemoveAll");

    public bool Remove(string prefixFolder)
    {
        Record("RemoveDrive");
        HasDrive &= !Removes;
        return Removes;
    }

    public void Create(string prefixFolder, SteamInstall install)
    {
        Record("CreateDrive");
        HasDrive = true;
    }

    public Task<IAsyncDisposable> SignOffForDockAsync(CancellationToken cancellationToken)
    {
        Record("SignOff");
        cancellationToken.ThrowIfCancellationRequested();
        if (LeaseActive)
        {
            throw new InvalidOperationException("A lease is active.");
        }

        LeaseActive = true;
        return Task.FromResult<IAsyncDisposable>(new Lease(this));
    }

    public Task<DockTokenHandover> HandTokenOverAsync(CancellationToken cancellationToken)
    {
        Record("HandOver");
        cancellationToken.ThrowIfCancellationRequested();
        HostHasToken = Handover == DockTokenHandover.HandedOver;
        return Task.FromResult(Handover);
    }

    public bool SetToken(ReadOnlyMemory<byte> token) => throw new InvalidOperationException("The hand-off sets the token.");

    public void Clear()
    {
        HostHasToken = false;
        Record("ClearToken");
    }

    public async Task<Stream> OpenAsync(Uri address, CancellationToken cancellationToken)
    {
        lock (Requests)
        {
            Requests.Add(address);
        }

        if (PackageGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        return Failures.TryGetValue("Package", out var failure) ? throw failure : new MemoryStream(s_package, writable: false);
    }

    private static ClientPinTable Table()
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(s_package));
        var json = $$"""
            {"schema":1,"updateServer":"https://updates.example.com/","builds":[{"id":"{{Build}}","packages":[
              {"file":"{{Package}}","size":{{s_package.Length}},"sha256":"{{hash}}"}],
              "library":{"file":"{{ClientLibraryPin.RequiredFile}}","size":1,"sha256":"{{hash}}"},"unpackedListSha256":"{{hash}}"}]}
            """;
        return ClientPinReader.Read(Encoding.UTF8.GetBytes(json)).Table
            ?? throw new InvalidOperationException("The test's pins were refused.");
    }

    private void Record(string call)
    {
        Calls.Add(call);
        if (During.TryGetValue(call, out var during))
        {
            during();
        }

        if (Failures.TryGetValue(call, out var failure))
        {
            throw failure;
        }
    }

    private sealed class Lease(FakeDock owner) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            owner.Record("EndLease");
            if (owner.LeaseGate is { } gate)
            {
                await gate.Task;
            }

            owner.LeaseActive = false;
        }
    }
}
