// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;

namespace Paneport.Tests.Fakes;

// A session that records its calls in order and fails the ones a test asks it to, as the host would
// with a status.
internal sealed class FakeGameSession : IGameSession, IGameScreen, IAppExit
{
    private readonly List<string> _calls = [];

    public IReadOnlyList<string> Calls => _calls;

    public string? Unavailable { get; set; }

    public string? StartFailure { get; set; }

    public string? LaunchFailure { get; set; }

    // The host's message of a failed launch, such as the one that names the program's exit code.
    public string? LaunchFailureMessage { get; set; }

    public string? BeginStopFailure { get; set; }

    public string? StopFailure { get; set; }

    // What showing the game screen fails with, such as a view that cannot be made.
    public Exception? ShowFailure { get; set; }

    public ulong Process { get; set; } = 7;

    // Runs inside LaunchAsync before it returns or fails, such as to raise the process's exit first.
    public Action? DuringLaunch { get; set; }

    // Runs inside Stop before it returns or fails, such as to hand out what the host captured by then.
    public Action? DuringStop { get; set; }

    public GameSessionConfig? Config { get; private set; }

    public string? PrefixFolder { get; private set; }

    // The refresh rate that the screen reports, which a frame rate cap must divide.
    public double RefreshRate { get; set; } = 60;

    // The size of the screen in its own pixels, which MetalFX upscales to.
    public ScreenPixels Pixels { get; set; } = new(2622, 1206);

    // The graphics settings that the game screen was shown with, or null before it was shown.
    public GameGraphics? ShownWith { get; private set; }

    public PresetMouse? ShownTouch { get; private set; }

    // The size of the screen when the game screen was shown, which makes the monitor of the game.
    public ScreenPixels ShownAt { get; private set; }

    // Whether the app is held in landscape, and how often a launch asked for it.
    public bool HoldsLandscape { get; private set; }

    public int LandscapeHolds { get; private set; }

    // Runs while a launch waits for the screen to turn, such as to turn it.
    public Func<CancellationToken, Task>? DuringHold { get; set; }

    public void Start(GameSessionConfig config, string prefixFolder)
    {
        _calls.Add("Start");
        Config = config;
        PrefixFolder = prefixFolder;
        Fail(StartFailure);
    }

    public Task<ulong> LaunchAsync(GameSessionConfig config)
    {
        _calls.Add("Launch");
        DuringLaunch?.Invoke();
        Fail(LaunchFailure, LaunchFailureMessage);
        return Task.FromResult(Process);
    }

    public void Terminate(ulong process) => _calls.Add($"Terminate({process})");

    public void BeginStop()
    {
        _calls.Add("BeginStop");
        Fail(BeginStopFailure);
    }

    public void Stop()
    {
        _calls.Add("Stop");
        DuringStop?.Invoke();
        Fail(StopFailure);
    }

    public Task HoldLandscapeAsync(CancellationToken cancellationToken)
    {
        HoldsLandscape = true;
        LandscapeHolds++;
        return DuringHold?.Invoke(cancellationToken) ?? Task.CompletedTask;
    }

    public Task ShowAsync(GameGraphics graphics, PresetMouse? touch = null)
    {
        _calls.Add("Show");
        ShownWith = graphics;
        ShownTouch = touch;
        ShownAt = Pixels;
        return ShowFailure is { } failure ? Task.FromException(failure) : Task.CompletedTask;
    }

    public void Hide()
    {
        _calls.Add("Hide");
        HoldsLandscape = false;
    }

    public void EndApp() => _calls.Add("EndApp");

    private static void Fail(string? status, string? message = null)
    {
        if (status is not null)
        {
            throw new NativeHostException(status, message ?? "The test fails the call.", null);
        }
    }
}

// A prefix installer that makes no files.
internal sealed class FakePrefixInstaller : IPrefixInstaller
{
    private readonly List<string> _installed = [];

    public IReadOnlyList<string> Installed => _installed;

    public PrefixInstallOutcome Outcome { get; set; } = PrefixInstallOutcome.AlreadyCurrent;

    // When set, InstallAsync waits for it, so that a test holds a launch in its Preparing phase.
    public TaskCompletionSource? Gate { get; set; }

    public async Task<PrefixInstallResult> InstallAsync(string prefixName, CancellationToken cancellationToken)
    {
        _installed.Add(prefixName);
        if (Gate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        return new PrefixInstallResult(
            Outcome, "prefixes/" + prefixName, 1, 1, Outcome == PrefixInstallOutcome.Failed ? "test" : null);
    }

    // Deletes a title's own Windows files, where a test looks at them. Without it there are none to
    // delete.
    public IPrefixInstaller? Files { get; set; }

    // When set, DeleteOwnAsync waits for it, so that a test sees the pages while the deletion runs.
    public TaskCompletionSource? DeletionGate { get; set; }

    public async Task<bool> DeleteOwnAsync(TitleId id, Func<bool> isSessionThere, CancellationToken cancellationToken)
    {
        if (DeletionGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        return Files is null || await Files.DeleteOwnAsync(id, isSessionThere, cancellationToken);
    }

    // The prefixes folder; a test that looks at files gives a real one.
    public string Root { get; init; } = "/prefixes";

    public string PathOf(string prefixName) => Path.Combine(Root, prefixName);
}
