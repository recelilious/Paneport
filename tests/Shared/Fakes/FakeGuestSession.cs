// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;

namespace Paneport.Tests.Fakes;

// A guest session whose calls a test records and can make fail one by one. The prefix install
// completes when the test says so, as the installer does on its own thread.
internal sealed class FakeGuestSession : IGuestSession
{
    public static readonly GuestProgram Console = new("console.exe", "console.exe", [], "Prints a few lines and exits.");

    public static readonly GuestProgram Pool = new("pool.exe requests", "pool.exe", ["requests"], "Asks for executable memory.");

    private readonly TaskCompletionSource<PrefixInstallResult> _prefix = new();
    private readonly List<string> _calls = [];

    public string? Unavailable { get; set; }

    public IReadOnlyList<GuestProgram> Programs { get; set; } = [Console, Pool];

    public GuestProgram? Sample { get; set; } = Console;

    public Task<PrefixInstallResult> PrefixInstall => _prefix.Task;

    // The calls in order, such as "Start", "Launch(console.exe)", "Terminate(7)" and "Stop".
    public IReadOnlyList<string> Calls => _calls;

    // What each call throws; null for none. A start that fails leaves no session behind.
    public Exception? StartFailure { get; set; }

    public Exception? LaunchFailure { get; set; }

    public Exception? TerminateFailure { get; set; }

    public Exception? StopFailure { get; set; }

    // Runs inside Start, so that a test sees what the console shows at that moment.
    public Action? OnStart { get; set; }

    // When set, a launch waits for it, so that a test can look at the console while a run starts.
    public TaskCompletionSource? LaunchGate { get; set; }

    public ulong ProcessHandle { get; set; } = 7;

    public static PrefixInstallResult Installed(int files = 3, int milliseconds = 120) => new(
        PrefixInstallOutcome.Installed,
        "Library/Application Support/prefixes/default",
        1,
        1,
        MaterializedFiles: files,
        MaterializeTime: TimeSpan.FromMilliseconds(milliseconds));

    public void CompletePrefix(PrefixInstallResult? result = null) => _prefix.SetResult(result ?? Installed());

    public void FailPrefix(Exception exception) => _prefix.SetException(exception);

    public void Start()
    {
        _calls.Add("Start");
        OnStart?.Invoke();
        if (StartFailure is { } failure)
        {
            throw failure;
        }
    }

    public async Task<ulong> LaunchAsync(GuestProgram program)
    {
        _calls.Add($"Launch({program.Name})");
        if (LaunchGate is { } gate)
        {
            await gate.Task;
        }

        return LaunchFailure is { } failure ? throw failure : ProcessHandle;
    }

    public void Terminate(ulong process)
    {
        _calls.Add($"Terminate({process})");
        if (TerminateFailure is { } failure)
        {
            throw failure;
        }
    }

    public void Stop()
    {
        _calls.Add("Stop");
        if (StopFailure is { } failure)
        {
            throw failure;
        }
    }
}
