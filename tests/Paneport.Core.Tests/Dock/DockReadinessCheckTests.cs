// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Dock;
using Paneport.Core.Security;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// S8.0.1: the checks before a Dock launch that change nothing, in their order (docs/design/dock-host.md
// section 4.1, steps 2 to 4). The launch flow's use of them is in DockLaunchTests.
public sealed class DockReadinessCheckTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly RecordingLog _log = new();
    private readonly FakeDock _dock;

    public DockReadinessCheckTests() => _dock = new FakeDock(_folder.Path, new FakeUiDispatcher(), _log);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task EachCheckComesAfterTheOneBeforeIt()
    {
        _dock.Tokens.SignIn = null;
        var readiness = _dock.Services.Readiness;

        Assert.Equal(DockRefusal.ThirtyBitSteam, (await readiness.CheckAsync(Settings(TitleArchitecture.X86, steamApi: true), Token)).Refusal);
        Assert.Equal(DockRefusal.ThirtyBit, (await readiness.CheckAsync(Settings(TitleArchitecture.X86, steamApi: null), Token)).Refusal);
        Assert.Empty(_dock.Tokens.Calls);
        Assert.Equal(DockRefusal.NotSignedIn, (await readiness.CheckAsync(Settings(), Token)).Refusal);

        _dock.Tokens.SignIn = new SavedSignIn("made-up", new Secret("made-up-token"));
        Assert.Equal(
            new DockReadiness(DockRefusal.PackagesMissing, FakeDock.Build, FakeDock.PackageSize),
            await readiness.CheckAsync(Settings(), Token));

        _dock.StorePackage();
        Assert.Equal(new DockReadiness(null, FakeDock.Build), await readiness.CheckAsync(Settings(), Token));
        Assert.Empty(_dock.Requests);
    }

    [Fact]
    public async Task AnEmptyTableAnswersAtOnceAndReadsNoSignIn()
    {
        var dock = new FakeDock(_folder.Path, new FakeUiDispatcher(), _log, pinned: false);

        var check = dock.Services.Readiness.CheckAsync(Settings(), Token);

        Assert.True(check.IsCompletedSuccessfully);
        Assert.Equal(DockReadiness.NotSupported, await check);
        Assert.Empty(dock.Tokens.Calls);
    }

    [Fact]
    public async Task ASignInThatCannotBeReadIsARefusalAndOnlyItsTypeIsLogged()
    {
        _dock.Tokens.ReadGate = new TaskCompletionSource();
        _dock.Tokens.ReadGate.SetException(new InvalidOperationException("made-up secret"));

        var readiness = await _dock.Services.Readiness.CheckAsync(Settings(), Token);

        Assert.Equal(DockRefusal.CheckFailed, readiness.Refusal);
        Assert.Equal(DockTexts.CheckFailed, readiness.Text);
        var line = Assert.Single(_log.Lines);
        Assert.Contains(nameof(InvalidOperationException), line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", line.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACancelledCheckIsCancelled()
    {
        _dock.Tokens.ReadGate = new TaskCompletionSource();
        using var stop = new CancellationTokenSource();
        var check = _dock.Services.Readiness.CheckAsync(Settings(), stop.Token);

        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => check);
    }

    private static EffectiveTitleSettings Settings(TitleArchitecture? architecture = null, bool? steamApi = true) =>
        CompatPrecedence.Merge(
            TestEntries.SteamId,
            TestEntries.Steam() with { Architecture = architecture, Drm = new DrmClassification { SteamApi = steamApi } },
            null);
}
