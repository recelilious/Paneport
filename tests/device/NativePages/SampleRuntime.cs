// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Paneport.Core.Launch;
using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;

namespace Paneport.DeviceTest.NativePages;

// What a start needs, so that the pages offer one: the simulator has no Windows runtime, and nothing here runs. A
// started game goes on until SamplePhone says that it ended.
// The screen has the refresh rate of the newer iPhones, so that the limits are the same on every simulator.
internal sealed class SampleRuntime : IGameSession, IGameScreen, IPrefixInstaller, IBackupMarks, ISteamClassification
{
    public event EventHandler<uint>? Classified
    {
        add { }
        remove { }
    }

    public event EventHandler<uint>? ScanningChanged
    {
        add { }
        remove { }
    }

    public string? Unavailable => null;

    public double RefreshRate => 120;

    public ScreenPixels Pixels => ScreenPixels.Unknown;

    public void Start(GameSessionConfig config, string prefixFolder)
    {
    }

    public Task<ulong> LaunchAsync(GameSessionConfig config) => Task.FromResult(SamplePhone.Program);

    public void Terminate(ulong process)
    {
    }

    public void BeginStop()
    {
    }

    public void Stop()
    {
    }

    public Task HoldLandscapeAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task ShowAsync(GameGraphics graphics, TouchMouseMode? touch = null) => Task.CompletedTask;

    public void Hide()
    {
    }

    public Task<PrefixInstallResult> InstallAsync(string prefixName, CancellationToken cancellationToken) =>
        Task.FromResult(new PrefixInstallResult(PrefixInstallOutcome.AlreadyCurrent, prefixName, 1, 1, null));

    public string PathOf(string prefixName) => prefixName;

    public void SetExcluded(string path)
    {
    }

    public bool? IsExcluded(string path) => true;

    public SteamScan? LatestOf(uint appId) => null;

    public bool IsScanning(uint appId) => false;

    public Task<SteamScan?> ClassifyAsync(uint appId, CancellationToken cancellationToken) =>
        Task.FromResult<SteamScan?>(null);
}
