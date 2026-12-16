// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Launch;

// Stage M7.2 (docs/design/steam-classification.md sections 6 and 8): the launch source over the real
// classifier, the app manifests and the compatibility database, with only the library manager
// faked.
public sealed class SteamLaunchSourceTests : IDisposable
{
    private const uint AppId = 4_100_000_740;

    private readonly TemporaryFolder _root = new();
    private readonly RecordingLog _log = new();
    private readonly FakeSteamLibrary _library = new();
    private readonly List<IDisposable> _disposables = [];
    private int _scans;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        foreach (var disposable in _disposables)
        {
            disposable.Dispose();
        }

        _root.Dispose();
    }

    [Fact]
    public async Task ATitleWithoutAnAppManifestIsNotInstalled()
    {
        using var builder = new SteamInstallBuilder(AppId, "clean", _log);
        _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        var source = Source(new AppManifestInstalls(builder.Folders, new PhysicalFileSystem(), _log));

        var prepared = await source.PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.NotInstalled, prepared.Decision.Verdict);
        Assert.Equal([SteamLaunchReason.NotInstalled], prepared.Decision.Reasons);
        Assert.Null(prepared.Install);
        Assert.Equal(0, _scans);
    }

    [Fact]
    public async Task ATitleTheLibraryDoesNotCountAsInstalledIsNotInstalled()
    {
        using var builder = new SteamInstallBuilder(AppId, "clean", _log);
        await builder.SaveManifestAsync();
        _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Downloading(0.4), installed: false));
        var source = Source(new AppManifestInstalls(builder.Folders, new PhysicalFileSystem(), _log));

        var prepared = await source.PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.NotInstalled, prepared.Decision.Verdict);
        Assert.Equal(0, _scans);
    }

    [Fact]
    public async Task ATitleWithAPendingUpdateIsNotScanned()
    {
        using var builder = new SteamInstallBuilder(AppId, "clean", _log);
        await builder.SaveManifestAsync();
        _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.UpdatePending, installed: true, updatePending: true));
        var source = Source(new AppManifestInstalls(builder.Folders, new PhysicalFileSystem(), _log));

        var prepared = await source.PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.UpdatePending, prepared.Decision.Verdict);
        Assert.Equal([SteamLaunchReason.UpdatePending], prepared.Decision.Reasons);
        Assert.Equal(0, _scans);
        Assert.False(File.Exists(DeviceFileOf()));
    }

    [Fact]
    public async Task AFailedScanGivesNotClassifiedWithFilesUnreadable()
    {
        var installs = new ScriptedInstalls();
        installs.Set(new SteamInstall(AppId, _root.FileOf("not-there"), "build 1"));
        _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        var source = Source(installs);

        var prepared = await source.PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.NotClassified, prepared.Decision.Verdict);
        Assert.Equal([SteamLaunchReason.FilesUnreadable], prepared.Decision.Reasons);
        Assert.Equal(1, _scans);
    }

    [Fact]
    public async Task ATitleWhoseManifestWentAwayWhileTheScanWaitedIsNotInstalled()
    {
        using var builder = new SteamInstallBuilder(AppId, "clean", _log);
        await builder.SaveManifestAsync();
        _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        var installs = new ScriptedInstalls();
        installs.Set(new SteamInstall(AppId, builder.InstallFolder, "build 1"));

        // The first search, the launch source's own, finds the title; the classifier's finds none.
        var searches = 0;
        installs.Before = (appId, _) =>
        {
            if (Interlocked.Increment(ref searches) == 2)
            {
                installs.Remove(appId);
            }

            return Task.CompletedTask;
        };
        var source = Source(installs);

        var prepared = await source.PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.NotInstalled, prepared.Decision.Verdict);
        Assert.Null(prepared.Install);
    }

    [Fact]
    public async Task AnUpdateThatBecameKnownDuringTheScanKeepsTheTitleFromStarting()
    {
        using var builder = new SteamInstallBuilder(AppId, "clean", _log);
        await builder.SaveManifestAsync();
        _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        var installs = new ScriptedInstalls();
        installs.Set(new SteamInstall(AppId, builder.InstallFolder, "build 1"));
        var searches = 0;
        installs.Before = (_, _) =>
        {
            if (Interlocked.Increment(ref searches) == 2)
            {
                _library.Publish(FakeSteamLibrary.Title(AppId, InstallState.UpdatePending, installed: true, updatePending: true));
            }

            return Task.CompletedTask;
        };
        var source = Source(installs);

        var prepared = await source.PrepareAsync(AppId, Token);

        Assert.Equal(SteamLaunchVerdict.UpdatePending, prepared.Decision.Verdict);
    }

    private string DeviceFileOf() => Path.Combine(_root.FileOf("device"), $"steam-{AppId}.json");

    private SteamLaunchSource Source(ISteamInstalls installs)
    {
        var device = new DeviceLayerStore(_root.FileOf("device"));
        _disposables.Add(device);
        var compat = new CompatDatabase(new BundledSnapshot(_root.FileOf("bundled")), device);
        var classifier = new SteamTitleClassifier(compat, installs, _log);
        classifier.Classified += (_, _) => Interlocked.Increment(ref _scans);
        _disposables.Add(classifier);
        return new SteamLaunchSource(_library, classifier, compat, installs);
    }
}
