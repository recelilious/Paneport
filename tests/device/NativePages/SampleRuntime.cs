// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Launch;
using Paneport.Core.Prefixes;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;

namespace Paneport.DeviceTest.NativePages;

// What a start needs, so that the pages offer one: the simulator has no Windows runtime, and nothing here runs. A
// started game goes on until SamplePhone says that it ended.
// The screen has the refresh rate of the newer iPhones, so that the limits are the same on every simulator.
internal sealed class SampleRuntime(SamplePhone? phone = null)
    : IGameSession, IGameScreen, IPrefixInstaller, IBackupMarks, ISteamClassification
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

    // The app's own screen of a game, where the pictures show one, and what has to be done before it takes the input.
    public IGameScreen? Screen { get; set; }

    public Task Ready { get; set; } = Task.CompletedTask;

    public string? Unavailable => null;

    public double RefreshRate => 120;

    public ScreenPixels Pixels => ScreenPixels.Unknown;

    public void Start(GameSessionConfig config, string prefixFolder)
    {
    }

    public async Task<ulong> LaunchAsync(GameSessionConfig config)
    {
        await (phone?.Starting?.Task ?? Task.CompletedTask);
        return SamplePhone.Program;
    }

    public void Terminate(ulong process)
    {
    }

    public void BeginStop()
    {
    }

    public void Stop()
    {
    }

    public async Task HoldLandscapeAsync(CancellationToken cancellationToken)
    {
        await Ready;
        await (Screen?.HoldLandscapeAsync(cancellationToken) ?? Task.CompletedTask);
    }

    // The launch only says that it failed, so what the app's screen threw is kept for the script.
    public async Task ShowAsync(GameGraphics graphics, PresetMouse? touch = null)
    {
        try
        {
            await (Screen?.ShowAsync(graphics, touch) ?? Task.CompletedTask);
        }
        catch (Exception exception)
        {
            if (phone is not null)
            {
                phone.Failure = exception;
            }

            throw;
        }
    }

    public void Hide() => Screen?.Hide();

    public Task<PrefixInstallResult> InstallAsync(string prefixName, CancellationToken cancellationToken) =>
        Task.FromResult(new PrefixInstallResult(PrefixInstallOutcome.AlreadyCurrent, prefixName, 1, 1, null));

    public string PathOf(string prefixName) => prefixName;

    public Task<bool> DeleteOwnAsync(
        Paneport.Core.Library.TitleId id, Func<bool> isSessionThere, CancellationToken cancellationToken) =>
        Task.FromResult(true);

    public void SetExcluded(string path)
    {
    }

    public bool? IsExcluded(string path) => true;

    public SteamScan? LatestOf(uint appId) => null;

    public bool IsScanning(uint appId) => false;

    public Task<SteamScan?> ClassifyAsync(uint appId, CancellationToken cancellationToken) =>
        Task.FromResult<SteamScan?>(null);
}
