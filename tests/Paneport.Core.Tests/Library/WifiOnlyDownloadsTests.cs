// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Settings;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Library;

/// <summary>The switch that lets downloads run on Wi-Fi only (<c>docs/design/library-and-downloads.md</c> section 12).</summary>
public sealed class WifiOnlyDownloadsTests
{
    private readonly FakeSteamLibrary _library = new();
    private readonly FakeSettingsStore _settings = new();
    private readonly RecordingLog _log = new();
    private readonly WifiOnlyDownloads _wifiOnly;
    private bool _usesCellularData;

    public WifiOnlyDownloadsTests() =>
        _wifiOnly = new WifiOnlyDownloads(_library, _settings, () => _usesCellularData, _log);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private void UseCellularData(bool uses)
    {
        _usesCellularData = uses;
        _wifiOnly.NetworkChanged();
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public async Task DownloadsWaitWhileItIsOnAndThePhoneUsesCellularData(bool on, bool cellular, bool waits)
    {
        _settings.Saved = AppSettings.Default with { DownloadsOnWifiOnly = on };
        _usesCellularData = cellular;

        await _wifiOnly.LoadAsync(Token);

        Assert.Equal(on, _wifiOnly.IsOn);
        Assert.Equal(waits ? [true] : [], _library.WifiWaits);
    }

    [Fact]
    public async Task ANewNetworkAndATurnCountAtOnce()
    {
        await _wifiOnly.LoadAsync(Token);

        UseCellularData(true);
        UseCellularData(true);
        Assert.Equal([true], _library.WifiWaits);

        var gate = _settings.SaveGate = new TaskCompletionSource();
        var saving = _wifiOnly.TurnAsync(false);
        Assert.Equal((false, false), (_wifiOnly.IsOn, saving.IsCompleted));
        Assert.Equal([true, false], _library.WifiWaits);
        gate.SetResult();
        Assert.True(await saving);

        Assert.True(await _wifiOnly.TurnAsync(true));
        UseCellularData(false);
        Assert.Equal([true, false, true, false], _library.WifiWaits);
    }

    [Fact]
    public async Task ATurnIsSavedBesideTheOtherSettings()
    {
        _settings.Saved = new AppSettings { Locale = "de-DE", DeveloperMode = true };

        Assert.True(await _wifiOnly.TurnAsync(false));

        Assert.Equal(
            new AppSettings { Locale = "de-DE", DeveloperMode = true, DownloadsOnWifiOnly = false }, _settings.Saved);
    }

    [Fact]
    public async Task ATurnThatCannotBeSavedCountsUntilTheAppEnds()
    {
        _usesCellularData = true;
        await _wifiOnly.LoadAsync(Token);
        _settings.SaveFailure = new IOException();

        Assert.False(await _wifiOnly.TurnAsync(false));

        Assert.False(_wifiOnly.IsOn);
        Assert.Equal([true, false], _library.WifiWaits);
    }

    // The settings page reads it beside the start of the app.
    [Fact]
    public async Task ATurnWhileTheSettingIsReadIsTheNewerOne()
    {
        var gate = _settings.LoadGate = new TaskCompletionSource();
        var loading = _wifiOnly.LoadAsync(Token);
        await _wifiOnly.TurnAsync(false);
        _settings.Saved = AppSettings.Default;

        gate.SetResult();
        await loading;

        Assert.False(_wifiOnly.IsOn);
    }

    [Fact]
    public async Task SettingsThatCannotBeReadLeaveItOnAndAreReadAgain()
    {
        _usesCellularData = true;
        _settings.LoadGate = new TaskCompletionSource();
        _settings.LoadGate.SetException(new IOException());
        await _wifiOnly.LoadAsync(Token);
        Assert.True(_wifiOnly.IsOn);
        Assert.Equal([true], _library.WifiWaits);

        _settings.LoadGate = null;
        _settings.Saved = AppSettings.Default with { DownloadsOnWifiOnly = false };
        await _wifiOnly.LoadAsync(Token);

        Assert.False(_wifiOnly.IsOn);
        Assert.Equal([true, false], _library.WifiWaits);
    }
}
