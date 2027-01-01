// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.Core.Tests.Launch;

// A minimal library manager for the classifier's tests (docs/design/steam-classification.md
// section 12): a state the test sets, a pending set, and a hold that does nothing.
internal sealed class FakeSteamLibrary : ISteamLibrary
{
    private readonly HashSet<uint> _pending = [];
    private SteamLibraryState _state = SteamLibraryState.Empty;

    public event EventHandler? Changed;

    public SteamLibraryState State
    {
        get => _state;
        set => _state = value;
    }

    public static SteamTitle Title(uint appId, InstallState install, bool installed, bool updatePending = false) =>
        new(appId, "Copper Orchard", "game", install) { IsOwned = true, IsInstalled = installed, IsUpdatePending = updatePending };

    // Sets the state and raises Changed, with the pending set following the titles.
    public void Publish(params SteamTitle[] titles)
    {
        _state = new SteamLibraryState(titles, []);
        _pending.Clear();
        foreach (var title in titles.Where(title => title.IsUpdatePending))
        {
            _pending.Add(title.AppId);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool IsUpdatePending(uint appId)
    {
        UpdateAsked?.Invoke();
        return _pending.Contains(appId);
    }

    // The holds that were taken, and how many of them were not given back.
    public int Holds { get; private set; }

    public int Held { get; private set; }

    // Runs at each question whether an update is pending, so that one can become known between two.
    public Action? UpdateAsked { get; set; }

    public Task<IAsyncDisposable> HoldAsync(string reason, CancellationToken cancellationToken)
    {
        Holds++;
        Held++;
        return Task.FromResult<IAsyncDisposable>(new Hold(this));
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task SyncAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<InstallAnswer> InstallAsync(uint appId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task PauseAsync(uint appId) => Task.CompletedTask;

    public Task<InstallAnswer> ResumeAsync(uint appId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task MoveToFrontAsync(uint appId) => Task.CompletedTask;

    public Task CancelAsync(uint appId) => Task.CompletedTask;

    public Task RemoveAsync(uint appId, CancellationToken cancellationToken) => Task.CompletedTask;

    public void AddSignOutStep(Func<CancellationToken, Task> signOutStep)
    {
    }

    public Task SignOutAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public void SetForeground(bool isForeground)
    {
    }

    public void SetWaitsForWifi(bool waits)
    {
    }

    public bool KeptRunning => false;

    private sealed class Hold(FakeSteamLibrary library) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            library.Held--;
            return ValueTask.CompletedTask;
        }
    }
}
