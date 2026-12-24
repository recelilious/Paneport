// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.DeviceTest.NativePages;

// A Steam library that changes only when it is told to: every request gets the same answer, and nothing happens.
internal sealed class SampleSteamLibrary(SteamLibraryState state) : ISteamLibrary
{
    public event EventHandler? Changed;

    public SteamLibraryState State { get; private set; } = state;

    public InstallAnswer Answer { get; set; } = InstallAnswer.Accepted;

    public bool KeptRunning => false;

    public void Publish(SteamLibraryState state)
    {
        State = state;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task SyncAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<InstallAnswer> InstallAsync(uint appId, CancellationToken cancellationToken) =>
        Task.FromResult(Answer);

    public Task PauseAsync(uint appId) => Task.CompletedTask;

    public Task<InstallAnswer> ResumeAsync(uint appId, CancellationToken cancellationToken) =>
        Task.FromResult(Answer);

    public Task MoveToFrontAsync(uint appId) => Task.CompletedTask;

    public Task CancelAsync(uint appId) => Task.CompletedTask;

    public Task RemoveAsync(uint appId, CancellationToken cancellationToken) => Task.CompletedTask;

    public bool IsUpdatePending(uint appId) => State.Titles.Any(title => title.AppId == appId && title.IsUpdatePending);

    public Task<IAsyncDisposable> HoldAsync(string reason, CancellationToken cancellationToken) =>
        Task.FromResult<IAsyncDisposable>(new Hold());

    public void AddSignOutStep(Func<CancellationToken, Task> signOutStep)
    {
    }

    public Task SignOutAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public void SetForeground(bool isForeground)
    {
    }

    private sealed class Hold : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
