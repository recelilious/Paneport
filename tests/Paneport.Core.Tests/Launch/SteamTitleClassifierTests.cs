// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Security.Cryptography;
using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Launch;

// Stage M7.2 (docs/design/steam-classification.md sections 5 to 7 and 12): the classifier's device
// file, when the scan runs, and that it never changes an install folder.
public sealed class SteamTitleClassifierTests : IDisposable
{
    private const uint AppId = 4_100_000_730;
    private const string BundledSlug = "copper-orchard-steam";

    private readonly TemporaryFolder _root = new();
    private readonly RecordingLog _log = new();
    private readonly List<SteamInstallBuilder> _builders = [];
    private readonly List<IDisposable> _disposables = [];
    private int _scans;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string BundledFolder => _root.FileOf("bundled");

    private string DeviceFolder => _root.FileOf("device");

    private static TitleId Id => TitleId.Steam(AppId);

    public void Dispose()
    {
        foreach (var disposable in _disposables)
        {
            disposable.Dispose();
        }

        foreach (var builder in _builders)
        {
            builder.Dispose();
        }

        _root.Dispose();
    }

    [Fact]
    public async Task CleanInstallWithABundledEntryWritesTheDeviceFile()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        var classifier = Classifier(builder);

        var scan = await classifier.ClassifyAsync(AppId, Token);

        Assert.False(scan!.Failed);
        Assert.Same(scan, classifier.LatestOf(AppId));
        Assert.True(File.Exists(DeviceFileOf()));
        var entry = await DeviceEntryAsync();
        Assert.Equal(BundledSlug, entry!.Id.Slug);
        Assert.Equal(AppId, entry.Id.SteamAppId);
        Assert.False(entry.Drm!.SteamApi);
        Assert.False(entry.Drm.SteamStub);
        Assert.False(entry.Drm.SteamAppIdFile);
        Assert.Equal(CegStatus.Unknown, entry.Drm.Ceg);
        Assert.Equal(TitleArchitecture.X64, entry.Architecture);
        Assert.Null(entry.Executable);
        Assert.Null(entry.Launch);
    }

    [Fact]
    public async Task WithoutABundledEntryTheSlugIsTheDefaultAndSteamStubIsNotRuledOut()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);

        var scan = await classifier.ClassifyAsync(AppId, Token);

        var entry = await DeviceEntryAsync();
        Assert.Equal($"steam-{AppId}", entry!.Id.Slug);
        Assert.True(entry.Drm!.SteamStub);
        Assert.Contains(scan!.Result!.Findings, finding => finding.Reason == ClassificationReason.NoMainProgram);
    }

    [Fact]
    public async Task SteamApiFileAndAppIdFileAreWritten()
    {
        var builder = Install("steam-api-file");
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        await Classifier(builder).ClassifyAsync(AppId, Token);

        var entry = await DeviceEntryAsync();
        Assert.True(entry!.Drm!.SteamApi);
        Assert.False(entry.Drm.SteamAppIdFile);
    }

    [Fact]
    public async Task OtherFieldsOfAnExistingDeviceEntryAreKeptWhileDrmIsReplaced()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        var classifier = Classifier(builder);
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = "kept-slug" },
            MemoryEstimateMiB = 2048,
            Graphics = new GraphicsSettings { RenderScale = 0.75 },
            Drm = new DrmClassification { SteamApi = true, SteamStub = true, SteamAppIdFile = true, Ceg = CegStatus.Unknown },
        });

        await classifier.ClassifyAsync(AppId, Token);

        var entry = await DeviceEntryAsync();
        Assert.Equal(2048, entry!.MemoryEstimateMiB);
        Assert.Equal(0.75, entry.Graphics!.RenderScale);
        Assert.Equal("kept-slug", entry.Id.Slug);
        Assert.False(entry.Drm!.SteamApi);
        Assert.False(entry.Drm.SteamStub);
        Assert.False(entry.Drm.SteamAppIdFile);
    }

    [Fact]
    public async Task ARejectedDeviceFileIsReplacedByAValidEntry()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        Directory.CreateDirectory(DeviceFolder);
        await File.WriteAllTextAsync(DeviceFileOf(), "{ this is not json", Token);
        var classifier = Classifier(builder);

        await classifier.ClassifyAsync(AppId, Token);

        var loaded = await DeviceStore().LoadAsync(Id, Token);
        Assert.Equal(TitleEntryStatus.Loaded, loaded.Status);
        Assert.False(loaded.Entry!.Drm!.SteamApi);
    }

    [Fact]
    public async Task AnUnreadableFolderFailsTheScanAndRemovesDrmFromTheDeviceEntry()
    {
        var missing = _root.FileOf("not-there");
        var classifier = Classifier(new FixedInstalls(new SteamInstall(AppId, missing, "build 1")));
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = "kept-slug" },
            MemoryEstimateMiB = 2048,
            Drm = TestEntries.Clean,
        });

        var scan = await classifier.ClassifyAsync(AppId, Token);

        Assert.True(scan!.Failed);
        Assert.Same(scan, classifier.LatestOf(AppId));
        var entry = await DeviceEntryAsync();
        Assert.Null(entry!.Drm);
        Assert.Equal(2048, entry.MemoryEstimateMiB);
    }

    [Fact]
    public async Task AnUnreadableFolderCreatesNoDeviceFileWhenThereWasNone()
    {
        var classifier = Classifier(new FixedInstalls(new SteamInstall(AppId, _root.FileOf("not-there"), "build 1")));

        var scan = await classifier.ClassifyAsync(AppId, Token);

        Assert.True(scan!.Failed);
        Assert.False(File.Exists(DeviceFileOf()));
    }

    [Fact]
    public async Task EnsureCurrentScansOnceForTheSameContent()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);

        var first = await classifier.EnsureCurrentAsync(AppId, Token);
        var second = await classifier.EnsureCurrentAsync(AppId, Token);

        Assert.Same(first, second);
        Assert.Equal(1, _scans);
    }

    [Fact]
    public async Task EnsureCurrentScansAgainWhenTheContentChangesAndSeesANewSteamApi()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        var classifier = Classifier(builder);
        var first = await classifier.EnsureCurrentAsync(AppId, Token);
        Assert.False((await DeviceEntryAsync())!.Drm!.SteamApi);

        builder.AddFile("steam_api.dll", new SyntheticImage { IsDll = true }.Build());
        await builder.UpdateManifestAsync(1001, 112);
        var second = await classifier.EnsureCurrentAsync(AppId, Token);

        Assert.NotSame(first, second);
        Assert.Equal(2, _scans);
        Assert.True((await DeviceEntryAsync())!.Drm!.SteamApi);
    }

    [Fact]
    public async Task EnsureCurrentScansAgainAfterAFailedScan()
    {
        var installs = new FixedInstalls(new SteamInstall(AppId, _root.FileOf("not-there"), "build 1"));
        var classifier = Classifier(installs);
        await classifier.EnsureCurrentAsync(AppId, Token);

        var again = await classifier.EnsureCurrentAsync(AppId, Token);

        Assert.True(again!.Failed);
        Assert.Equal(2, _scans);
    }

    [Fact]
    public async Task ATitleThatIsNotInstalledGivesNullAndWritesNothing()
    {
        var builder = Install("clean");
        var classifier = Classifier(builder);

        Assert.Null(await classifier.EnsureCurrentAsync(AppId, Token));
        Assert.Null(await classifier.ClassifyAsync(AppId, Token));

        Assert.False(File.Exists(DeviceFileOf()));
        Assert.Null(classifier.LatestOf(AppId));
        Assert.Equal(0, _scans);
    }

    [Fact]
    public async Task ATitleThatBecomesInstalledIsScannedInTheBackground()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);
        var library = new FakeSteamLibrary();
        library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Downloading(0.5), installed: false));
        classifier.Follow(library);
        await classifier.WhenIdleAsync();
        Assert.Equal(0, _scans);

        library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        await classifier.WhenIdleAsync();

        Assert.Equal(1, _scans);
        Assert.NotNull(classifier.LatestOf(AppId));
        Assert.True(File.Exists(DeviceFileOf()));
    }

    [Fact]
    public async Task ATitleWithAPendingUpdateIsScannedOnlyOnceTheUpdateIsDone()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);
        var library = new FakeSteamLibrary();
        library.Publish(FakeSteamLibrary.Title(AppId, InstallState.UpdatePending, installed: true, updatePending: true));
        classifier.Follow(library);
        await classifier.WhenIdleAsync();
        Assert.Equal(0, _scans);

        library.Publish(FakeSteamLibrary.Title(AppId, InstallState.UpdatePending, installed: true, updatePending: true));
        await classifier.WhenIdleAsync();
        Assert.Equal(0, _scans);

        library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));
        await classifier.WhenIdleAsync();
        Assert.Equal(1, _scans);
    }

    [Fact]
    public async Task AtFollowTimeOnlyAnInstalledTitleWithoutAComputedResultIsScanned()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = $"steam-{AppId}" },
            Drm = TestEntries.Clean,
        });
        var library = new FakeSteamLibrary();
        library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));

        classifier.Follow(library);
        await classifier.WhenIdleAsync();

        Assert.Equal(0, _scans);
    }

    [Fact]
    public async Task AtFollowTimeAnInstalledTitleWithoutAComputedResultIsScanned()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);
        await StoreAsync(new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = $"steam-{AppId}" },
            MemoryEstimateMiB = 512,
        });
        var library = new FakeSteamLibrary();
        library.Publish(FakeSteamLibrary.Title(AppId, InstallState.Installed, installed: true));

        classifier.Follow(library);
        await classifier.WhenIdleAsync();

        Assert.Equal(1, _scans);
        Assert.Equal(512, (await DeviceEntryAsync())!.MemoryEstimateMiB);
    }

    [Fact]
    public async Task ClassifyingAndEnsuringChangeNothingInTheInstallFolder()
    {
        var builder = Install("steam-api-file");
        await builder.SaveManifestAsync();
        WriteBundled(cegNo: true);
        var classifier = Classifier(builder);
        var before = Snapshot(builder.InstallFolder);

        await classifier.ClassifyAsync(AppId, Token);
        await classifier.EnsureCurrentAsync(AppId, Token);

        Assert.Equal(before, Snapshot(builder.InstallFolder));
        Assert.False(File.Exists(Path.Combine(builder.InstallFolder, "steam_appid.txt")));
        Assert.Empty(Directory.EnumerateFiles(builder.InstallFolder, "steam_appid.txt", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ACancelledTokenStoresNothing()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => classifier.ClassifyAsync(AppId, cancelled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => classifier.EnsureCurrentAsync(AppId, cancelled.Token));

        Assert.Null(classifier.LatestOf(AppId));
        Assert.False(File.Exists(DeviceFileOf()));
        Assert.Equal(0, _scans);
    }

    [Fact]
    public async Task TheLogNeverHoldsTheInstallFolderPath()
    {
        var builder = Install("clean");
        await builder.SaveManifestAsync();
        var classifier = Classifier(builder);
        await classifier.ClassifyAsync(AppId, Token);
        var failing = Classifier(new FixedInstalls(new SteamInstall(AppId, _root.FileOf("not-there"), "build 1")));
        await failing.ClassifyAsync(AppId, Token);

        Assert.NotEmpty(_log.Lines);
        Assert.All(_log.Lines, line =>
        {
            Assert.DoesNotContain(builder.InstallFolder, line.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(_root.Path, line.Message, StringComparison.OrdinalIgnoreCase);
        });
    }

    private static string[] Snapshot(string folder) =>
        [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(path => string.Join(
                '|',
                Path.GetRelativePath(folder, path),
                new FileInfo(path).Length,
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),
                File.GetLastWriteTimeUtc(path).Ticks))];

    private SteamInstallBuilder Install(string kind)
    {
        var builder = new SteamInstallBuilder(AppId, kind, _log);
        _builders.Add(builder);
        return builder;
    }

    private string DeviceFileOf() => Path.Combine(DeviceFolder, $"steam-{AppId}.json");

    private DeviceLayerStore DeviceStore()
    {
        var store = new DeviceLayerStore(DeviceFolder);
        _disposables.Add(store);
        return store;
    }

    private async Task<TitleEntry?> DeviceEntryAsync() => (await DeviceStore().LoadAsync(Id, Token)).Entry;

    private async Task StoreAsync(TitleEntry entry) => await DeviceStore().SaveAsync(entry, Token);

    private void WriteBundled(bool cegNo)
    {
        Directory.CreateDirectory(BundledFolder);
        var entry = new TitleEntry
        {
            Id = new TitleEntryId { SteamAppId = AppId, Slug = BundledSlug },
            Name = "Copper Orchard",
            Executable = new ExecutableSpec { Path = SyntheticFolder.MainProgram },
            Drm = new DrmClassification { Ceg = cegNo ? CegStatus.No : CegStatus.Unknown },
        };
        File.WriteAllBytes(Path.Combine(BundledFolder, $"steam-{AppId}.json"), TitleEntryJson.Write(entry, CompatLayer.Bundled));
    }

    private SteamTitleClassifier Classifier(SteamInstallBuilder builder) =>
        Classifier(new AppManifestInstalls(builder.Folders, new PhysicalFileSystem(), _log));

    private SteamTitleClassifier Classifier(ISteamInstalls installs)
    {
        var compat = new CompatDatabase(new BundledSnapshot(BundledFolder), DeviceStore());
        var classifier = new SteamTitleClassifier(compat, installs, _log);
        classifier.Classified += (_, _) => Interlocked.Increment(ref _scans);
        _disposables.Add(classifier);
        return classifier;
    }

    private sealed class FixedInstalls(SteamInstall install) : ISteamInstalls
    {
        public Task<SteamInstall?> FindAsync(uint appId, CancellationToken cancellationToken) =>
            Task.FromResult<SteamInstall?>(appId == install.AppId ? install : null);
    }
}
