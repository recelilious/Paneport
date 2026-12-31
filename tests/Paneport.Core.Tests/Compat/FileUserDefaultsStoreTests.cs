// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Heat;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Settings;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Compat;

// S8.5.6: the file of the user's defaults over a fake file system, and the older values that it takes
// from settings.json while it does not exist yet.
public sealed class FileUserDefaultsStoreTests : IDisposable
{
    private const string Folder = "/container/Library/Application Support/Paneport/settings";
    private const string FilePath = Folder + "/defaults.json";
    private const string KeptPath = Folder + "/defaults-unreadable.json";

    private const string Empty = "{\n  \"schemaVersion\": 1\n}\n";

    private readonly FakeFileSystem _files = new();
    private readonly FakeSettingsStore _settings = new();
    private readonly RecordingLog _log = new();
    private readonly FileUserDefaultsStore _store;

    public FileUserDefaultsStoreTests() => _store = new(Folder, _files, _log, _settings);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _store.Dispose();

    [Fact]
    public async Task EveryFieldSurvivesSavingAndLoading()
    {
        var saved = new UserDefaults
        {
            Runtimes = ["vcredist-v14-x86"],
            JitPoolMiB = 320,
            Translator = new Dictionary<string, string> { ["TSOEnabled"] = "0" },
            Graphics = new()
            {
                RenderScale = 0.5,
                MetalFx = MetalFxMode.Spatial,
                FrameRateCap = 30,
                HeatPreset = HeatPreset.Saving,
                AspectRatio = AspectRatio.Ratio16x10,
            },
            Prefix = PrefixMode.Isolated,
            TouchLayout = "standard",
            ControlPresets = new()
            {
                Kind = ControlPresetKind.KeyboardMouse,
                Gamepad = new() { Preset = "beside-picture", TouchMouse = true },
                KeyboardMouse = new() { Preset = "own-orchard", TouchMouse = false },
            },
            Play = new()
            {
                Display = DisplayMode.Side,
                Controls = ControlsMode.OnScreen,
                Touch = TouchMouseMode.Trackpad,
                Locale = "zh-TW",
            },
        };

        await _store.UpdateAsync(_ => saved, Token);
        var loaded = await _store.LoadAsync(Token);

        Assert.Equal(saved.Runtimes, loaded.Runtimes);
        Assert.Equal(saved.Translator, loaded.Translator);
        Assert.Equal(saved with { Runtimes = null, Translator = null }, loaded with { Runtimes = null, Translator = null });
    }

    [Fact]
    public async Task TheFileHoldsOnlyWhatIsSet()
    {
        await _store.UpdateAsync(saved => saved with { Play = new() { Locale = "it-IT" } }, Token);

        Assert.Equal(
            "{\n  \"schemaVersion\": 1,\n  \"play\": {\n    \"locale\": \"it-IT\"\n  }\n}\n", Text(FilePath));
    }

    [Fact]
    public async Task WithoutAFileAndWithoutOlderValuesNothingIsSetAndNothingIsWritten()
    {
        Assert.Equal(UserDefaults.Empty, await _store.LoadAsync(Token));
        Assert.Null(_files.Content(FilePath));
    }

    [Fact]
    public async Task AnOlderLanguageIsTaken()
    {
        _settings.Saved = AppSettings.Default with { Locale = "de-DE" };

        var loaded = await _store.LoadAsync(Token);

        Assert.Equal(new UserDefaults { Play = new() { Locale = "de-DE" } }, loaded);
        Assert.Contains("\"de-DE\"", Text(FilePath), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOlderTouchModeIsTaken()
    {
        _settings.Saved = AppSettings.Default with { TouchMouseMode = TouchMouseMode.Off };

        Assert.Equal(new UserDefaults { Play = new() { Touch = TouchMouseMode.Off } }, await _store.LoadAsync(Token));
    }

    [Fact]
    public async Task AnOlderHeatPresetIsTaken()
    {
        _settings.Saved = AppSettings.Default with { HeatPreset = HeatPreset.Performance };

        Assert.Equal(
            new UserDefaults { Graphics = new() { HeatPreset = HeatPreset.Performance } }, await _store.LoadAsync(Token));
    }

    // The other two differ, so that the file is written and shows that the value at the default stayed out.
    [Theory]
    [InlineData("locale")]
    [InlineData("touch")]
    [InlineData("heatPreset")]
    public async Task AnOlderValueAtTheAppsDefaultIsNotTaken(string untouched)
    {
        var fallback = AppSettings.Default;
        _settings.Saved = new AppSettings
        {
            Locale = untouched == "locale" ? fallback.Locale : "de-DE",
            TouchMouseMode = untouched == "touch" ? fallback.TouchMouseMode : TouchMouseMode.Off,
            HeatPreset = untouched == "heatPreset" ? fallback.HeatPreset : HeatPreset.Saving,
        };

        await _store.LoadAsync(Token);

        Assert.DoesNotContain($"\"{untouched}\"", Text(FilePath), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOlderLanguageThatTheAppDoesNotOfferIsNotTaken()
    {
        _settings.Saved = AppSettings.Default with { Locale = "xx-XX" };

        Assert.Equal(UserDefaults.Empty, await _store.LoadAsync(Token));
    }

    [Fact]
    public async Task TheFirstChangeKeepsTheOlderValues()
    {
        _settings.Saved = AppSettings.Default with { Locale = "de-DE" };

        await _store.UpdateAsync(saved => saved with { Prefix = PrefixMode.Isolated }, Token);

        Assert.Equal(
            new UserDefaults { Prefix = PrefixMode.Isolated, Play = new() { Locale = "de-DE" } },
            await _store.LoadAsync(Token));
    }

    [Fact]
    public async Task AFileThatExistsIgnoresTheOlderValues()
    {
        _settings.Saved = AppSettings.Default with { Locale = "de-DE" };
        Set(Empty);

        Assert.Equal(UserDefaults.Empty, await _store.LoadAsync(Token));
    }

    [Theory]
    [InlineData("not a file", "Json")]
    [InlineData("{ \"schemaVersion\": 2, \"later\": true }", "NewerSchemaVersion")]
    [InlineData("{ }", "MissingField")]
    [InlineData("{ \"schemaVersion\": 1, \"colour\": \"red\" }", "UnknownField")]
    [InlineData("{ \"schemaVersion\": 1, \"jitPoolMiB\": 100 }", "InvalidValue")]
    [InlineData("{ \"schemaVersion\": 1, \"translator\": { \"Unheard\": \"1\" } }", "NotAllowed")]
    [InlineData("{ \"schemaVersion\": 1, \"play\": { \"locale\": \"xx-XX\" } }", "InvalidValue")]
    public async Task AFileThatCannotBeReadCountsAsNothingSetAndIsKept(string content, string kind)
    {
        _settings.Saved = AppSettings.Default with { Locale = "de-DE" };
        Set(content);

        Assert.Equal(UserDefaults.Empty, await _store.LoadAsync(Token));
        Assert.Equal(content, Text(KeptPath));
        Assert.Equal(Empty, Text(FilePath));
        Assert.Equal(
            $"The user's defaults cannot be read ({kind}); nothing is set.", Assert.Single(_log.Lines).Message);

        // The older settings do not come back once the file has been put aside.
        Assert.Equal(UserDefaults.Empty, await _store.LoadAsync(Token));
    }

    [Theory]
    [InlineData("\"id\": { \"steamAppId\": 4100000310, \"slug\": \"copper-orchard\" }")]
    [InlineData("\"name\": \"Copper Orchard\"")]
    [InlineData("\"executable\": { \"path\": \"Orchard.exe\" }")]
    [InlineData("\"architecture\": \"x86\"")]
    [InlineData("\"drm\": { \"ceg\": \"no\" }")]
    [InlineData("\"launch\": \"dock\"")]
    [InlineData("\"graphicsApi\": [\"d3d9\"]")]
    [InlineData("\"memoryEstimateMiB\": 100")]
    [InlineData("\"environment\": {}")]
    [InlineData("\"helperPolicy\": {}")]
    [InlineData("\"rating\": \"runs\"")]
    [InlineData("\"reports\": []")]
    [InlineData("\"withoutSteam\": true")]
    public async Task AFieldThatOnlyATitleMayHaveIsRefused(string field)
    {
        Set($"{{ \"schemaVersion\": 1, {field} }}");

        Assert.Equal(UserDefaults.Empty, await _store.LoadAsync(Token));
        Assert.Equal("The user's defaults cannot be read (NotAllowed); nothing is set.", Assert.Single(_log.Lines).Message);
    }

    [Fact]
    public async Task AFileThatTheSystemCannotReadStaysAndTheLogNamesOnlyTheKind()
    {
        Set("{ \"schemaVersion\": 1, \"prefix\": \"isolated\" }");
        _files.FailReads = true;

        Assert.Equal(UserDefaults.Empty, await _store.LoadAsync(Token));
        await Assert.ThrowsAsync<IOException>(() => _store.UpdateAsync(saved => saved, Token));

        Assert.Equal(
            "Reading the user's defaults failed with IOException; nothing is set.", Assert.Single(_log.Lines).Message);
        _files.FailReads = false;
        Assert.Equal(PrefixMode.Isolated, (await _store.LoadAsync(Token)).Prefix);
    }

    [Fact]
    public async Task AnInterruptedWriteLeavesThePreviousFile()
    {
        await _store.UpdateAsync(saved => saved with { Prefix = PrefixMode.Isolated }, Token);
        _files.FailNextWrite = true;

        await Assert.ThrowsAsync<IOException>(
            () => _store.UpdateAsync(saved => saved with { Prefix = PrefixMode.Shared }, Token));

        Assert.Equal(PrefixMode.Isolated, (await _store.LoadAsync(Token)).Prefix);
        Assert.Null(_files.Content(FilePath + ".tmp"));
    }

    [Fact]
    public async Task AValueThatBreaksARuleIsNotSaved()
    {
        await Assert.ThrowsAsync<ArgumentException>(
            () => _store.UpdateAsync(saved => saved with { JitPoolMiB = 1 }, Token));

        Assert.Null(_files.Content(FilePath));
    }

    [Fact]
    public async Task TheDatabaseHandsTheDefaultsToTheMerge()
    {
        await _store.UpdateAsync(saved => saved with { TouchLayout = "my-layout" }, Token);
        using var folder = new TemporaryFolder();
        using var device = new DeviceLayerStore(folder.Path);
        var database = new CompatDatabase(new BundledSnapshot(folder.Path), device, _store);

        var title = await database.LoadAsync(TitleId.Steam(4_100_000_310), Token);

        Assert.Equal(("my-layout", "my-layout"), (title.Effective.TouchLayout, title.Defaults.TouchLayout));
    }

    private void Set(string content) => _files.SetContent(FilePath, Encoding.UTF8.GetBytes(content));

    private string Text(string path) => Encoding.UTF8.GetString(_files.Content(path)!);
}
