// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;

namespace Paneport.Tests.Fakes;

// A Steam library that a test sets up and moves: it publishes the states the test gives it, on the
// thread of the caller as the real one does, and records every call as a short text such as
// "install 4100000100". No call changes the state by itself.
internal sealed class FakeSteamLibrary : ISteamLibrary
{
    private readonly Lock _lock = new();
    private readonly List<string> _calls = [];
    private readonly List<bool> _foreground = [];
    private readonly List<bool> _wifiWaits = [];
    private SteamLibraryState _state = SteamLibraryState.Empty;

    public event EventHandler? Changed;

    public SteamLibraryState State
    {
        get
        {
            lock (_lock)
            {
                return _state;
            }
        }
    }

    // What InstallAsync and ResumeAsync answer.
    public InstallAnswer InstallAnswer { get; set; } = InstallAnswer.Accepted;

    // An exception that every call throws, or null.
    public Exception? Failure { get; set; }

    // Makes RemoveAsync throw this, or null; Failure is for every call.
    public Exception? RemoveFailure { get; set; }

    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_lock)
            {
                return [.. _calls];
            }
        }
    }

    // How many handlers listen to Changed, so that a test can see that a hidden page let go.
    public int Listeners => Changed?.GetInvocationList().Length ?? 0;

    public void Publish(SteamLibraryState state)
    {
        lock (_lock)
        {
            _state = state;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        OnStart?.Invoke();
        return Record("start");
    }

    public Task SyncAsync(CancellationToken cancellationToken) => Record("sync");

    public async Task<InstallAnswer> InstallAsync(uint appId, CancellationToken cancellationToken)
    {
        await Record($"install {appId}");
        return InstallAnswer;
    }

    public Task PauseAsync(uint appId) => Record($"pause {appId}");

    public async Task<InstallAnswer> ResumeAsync(uint appId, CancellationToken cancellationToken)
    {
        await Record($"resume {appId}");
        return InstallAnswer;
    }

    public Task MoveToFrontAsync(uint appId) => Record($"front {appId}");

    public Task CancelAsync(uint appId) => Record($"cancel {appId}");

    // Completes when RemoveAsync may go on, or null where nothing holds it back.
    public Task? RemoveGate { get; set; }

    public async Task RemoveAsync(uint appId, CancellationToken cancellationToken)
    {
        if (RemoveGate is { } gate)
        {
            await gate;
        }

        await (RemoveFailure is { } failure ? Task.FromException(failure) : Record($"remove {appId}"));
    }

    public bool IsUpdatePending(uint appId) => State.Titles.Any(title => title.AppId == appId && title.IsUpdatePending);

    // What HoldAsync does, or null where the pages never hold the downloads.
    public Func<string, CancellationToken, Task<IAsyncDisposable>>? OnHold { get; set; }

    public Task<IAsyncDisposable> HoldAsync(string reason, CancellationToken cancellationToken) =>
        OnHold?.Invoke(reason, cancellationToken) ?? throw new NotSupportedException("The pages never hold the downloads.");

    // The steps that were registered, which SignOutAsync runs in order, as the real library does.
    public List<Func<CancellationToken, Task>> SignOutSteps { get; } = [];

    public void AddSignOutStep(Func<CancellationToken, Task> signOutStep) => SignOutSteps.Add(signOutStep);

    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        foreach (var step in SignOutSteps)
        {
            await step(cancellationToken);
        }

        await Record("sign out");
    }

    public bool KeptRunning { get; set; }

    // What SetForeground does besides recording, and what StartAsync does, for the tests of the order.
    public Action<bool>? OnForeground { get; set; }

    public Action? OnStart { get; set; }

    public Exception? ForegroundFailure { get; set; }

    public IReadOnlyList<bool> ForegroundCalls
    {
        get
        {
            lock (_lock)
            {
                return [.. _foreground];
            }
        }
    }

    public void SetForeground(bool isForeground)
    {
        lock (_lock)
        {
            _foreground.Add(isForeground);
        }

        OnForeground?.Invoke(isForeground);
        if (ForegroundFailure is { } failure)
        {
            throw failure;
        }
    }

    // Each time that the library heard whether downloads wait for Wi-Fi, and what.
    public IReadOnlyList<bool> WifiWaits
    {
        get
        {
            lock (_lock)
            {
                return [.. _wifiWaits];
            }
        }
    }

    public void SetWaitsForWifi(bool waits)
    {
        lock (_lock)
        {
            _wifiWaits.Add(waits);
        }
    }

    private Task Record(string call)
    {
        lock (_lock)
        {
            _calls.Add(call);
        }

        return Failure is { } failure ? Task.FromException(failure) : Task.CompletedTask;
    }
}
