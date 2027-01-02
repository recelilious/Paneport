// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Net;
using Paneport.Core.Display;
using Paneport.Core.Receiving;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Receiving;

// What a head gives a FileReceiver: a container in a temporary folder, the loopback address, a
// clock and a UI thread that a test moves. Not a test.
internal sealed class ReceiverRig : IAsyncDisposable
{
    private readonly List<FileReceiver> _receivers = [];

    public ReceiverRig()
    {
        Ui = new FakeUiThread(Dispatcher);
        Awake = new KeepAwake(Dispatcher, on => ScreenStaysOn = on);
    }

    public static LocalAddress Own { get; } = new(IPAddress.Loopback, 8);

    // Another address of this computer, for a phone that changed networks.
    public static LocalAddress Other { get; } = new(new IPAddress([127, 0, 0, 2]), 8);

    public TransferWorkspace Workspace { get; } = new();

    public FakeTimeProvider Time { get; } = new();

    public FakeUiDispatcher Dispatcher { get; } = new() { KeepsAwaits = true };

    public FakeUiThread Ui { get; }

    public FakeAddress Address { get; } = new() { Current = Own };

    public FakePresence Presence { get; } = new();

    public KeepAwake Awake { get; }

    public bool ScreenStaysOn { get; private set; }

    // The ports to try; [0] takes any free one.
    public IReadOnlyList<int> Ports { get; set; } = [0];

    // Runs on the thread that asks for the free space, before it is given.
    public Action? AsksForRoom { get; set; }

    public static CancellationToken Token => TestContext.Current.CancellationToken;

    // One start of the app over the container. Nothing is taken again unless a test says so.
    public FileReceiver Create()
    {
        var receiver = new FileReceiver(new FileReceiverOptions
        {
            ContainerRoot = Workspace.Container,
            Storage = new StorageBootstrap(
                Workspace.Container, new PhysicalFileSystem(), Workspace.Marks, Workspace.Log),
            Gate = Workspace.Gate,
            GameRuns = () => Workspace.GameRuns,
            FreeBytes = _ =>
            {
                AsksForRoom?.Invoke();
                return Workspace.FreeBytes;
            },
            Address = Address,
            Dispatcher = Dispatcher,
            Time = Time,
            Log = Workspace.Log,
            Presence = Presence,
            Awake = Awake,
            Ports = Ports,
            TakenAgain = Workspace.TakenAgain,
        });
        _receivers.Add(receiver);
        return receiver;
    }

    // Waits for what other threads do, such as a part that the server is writing.
    public static async Task UntilAsync(Func<bool> condition)
    {
        for (var tries = 0; !condition(); tries++)
        {
            Assert.True(tries < 4000, "It never got there.");
            await Task.Delay(5, Token);
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var receiver in _receivers)
        {
            await receiver.DisposeAsync();
        }

        Workspace.Dispose();
    }

    internal sealed class FakeAddress : ILocalAddressSource
    {
        public LocalAddress? Current { get; set; }
    }

    internal sealed class FakePresence : IAppPresence
    {
        public AppPresence Current { get; private set; }

        public event EventHandler? Changed;

        public void Become(AppPresence presence)
        {
            Current = presence;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
