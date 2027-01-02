// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Library;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The page of the control presets (S8.5.16).</summary>
public sealed class PresetsPageTests : IDisposable
{
    private const uint AppId = 4_100_000_900;

    private readonly ImportWorkspace _workspace = new();
    private readonly RecordingLog _log = new();
    private readonly TitleId _id = TitleId.Steam(AppId);
    private readonly TitleId _other = TitleId.Steam(AppId + 1);
    private readonly ControlPresetLibrary _library;
    private readonly Clipboard _clipboard = new();
    private readonly PresetPages _pages;

    public PresetsPageTests()
    {
        _library = new(_workspace.Compat, _workspace.Presets, _log);
        _pages = new(_library, new ControlPresetDesk(), _clipboard);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task ThePageShowsTheGroupsTheDetailsAndTheMenus()
    {
        await _library.AddAsync(_id, Gamepad("Kite"), choose: true);
        var shared = await _library.AddAsync(null, Gamepad("Plum"), choose: false);
        await _library.ChooseAsync(_other, shared!);

        var page = await OpenAsync(_id);

        Assert.Equal(["use", "gamepad", "keys"], page.Groups.Select(group => group.Key));
        Assert.Equal(2, page.Groups[0].Rows.Count);
        var rows = Rows(page, "gamepad");
        var count = Gamepad("Kite").Controls.Count;
        Assert.Equal(
            [$"Only for this title · {count} controls", "Shared · 1 title uses it", "Built in"],
            rows.Take(3).Select(row => row.Detail));
        Assert.Equal([true, false, false], rows.Take(3).Select(row => row.IsChosen));
        Assert.Equal(
            ["Use as default", "Copy", "Export code", "Share with all titles", "Rename", "Delete"],
            Texts(rows[0].Menu));
        Assert.Equal(["Use as default", "Copy", "Export code", "Rename", "Delete"], Texts(rows[1].Menu));
        Assert.Equal(["Use as default", "Copy", "Export code"], Texts(rows[2].Menu));
        Assert.Equal(["Import a code", "New gamepad controls", "New keyboard and mouse controls"], Texts(page.Add));
    }

    [Fact]
    public async Task ARowKeepsItsObjectAndANewPresetBecomesTheDefault()
    {
        var page = await OpenAsync(null);
        Assert.Equal("A real controller works by the default one of these.", page.Groups.Single(group => group.Key == "gamepad").Footer);
        var full = Rows(page, "gamepad")[0];

        await RunAsync(page, page.Add, "New gamepad controls");

        var rows = Rows(page, "gamepad");
        Assert.Equal(("My gamepad", "Shared · the defaults use it", true), (rows[0].Name, rows[0].Detail, rows[0].IsChosen));
        Assert.Same(full, rows[1]);
        Assert.DoesNotContain("Share with all titles", Texts(rows[0].Menu));
    }

    [Fact]
    public async Task APastedPresetIsAsItWasWhenItWasCopied()
    {
        var kite = await _library.AddAsync(_id, Gamepad("Kite"), choose: false);
        var page = await OpenAsync(_id);
        Tap(Rows(page, "gamepad")[0].Menu, "Copy");
        Assert.Equal("Copied. You can paste it on the page of another title, or in a game.", page.Groups[^1].Footer);
        Assert.Equal(ControlPresetCode.Write(Gamepad("Kite")), _clipboard.Text);
        await _library.DeleteAsync(_id, kite!);

        var there = await OpenAsync(_other);
        await RunAsync(there, there.Add, "Paste “Kite”");

        var row = Rows(there, "gamepad")[0];
        Assert.Equal(("Kite", false), (row.Name, row.IsChosen));
        Assert.Equal(Gamepad("Kite").Controls.Count, row.Preset.Controls.Count);
    }

    [Fact]
    public async Task ARefusedNameIsAskedForAgain()
    {
        await _library.AddAsync(_id, Gamepad("Kite"), choose: false);
        var page = await OpenAsync(_id);
        Tap(Rows(page, "gamepad")[0].Menu, "Rename");
        Assert.Equal(("Rename", "Kite", 20), (page.NameQuestion!.Title, page.NameQuestion.Text, page.NameQuestion.MaxLength));

        page.NameQuestion.Ok.Execute("Full screen");
        Assert.Equal(("There is already a preset with this name.", null), (page.Refusal, page.NameQuestion));
        page.DismissRefusalCommand.Execute(null);
        Assert.Equal("Full screen", page.NameQuestion!.Text);
        page.NameQuestion.Ok.Execute("  ");
        Assert.Equal("This name cannot be used.", page.Refusal);
        page.DismissRefusalCommand.Execute(null);
        page.NameQuestion!.Ok.Execute("Pear");
        await page.Changed;

        Assert.Equal("Pear", Rows(page, "gamepad")[0].Name);
    }

    [Fact]
    public async Task TheQuestionBeforeADeletionSaysWhatFollows()
    {
        var shared = await _library.AddAsync(null, Gamepad("Plum"), choose: false);
        await _library.ChooseAsync(_other, shared!);
        await _library.AddAsync(_id, Gamepad("Kite"), choose: true);
        await _library.AddAsync(_id, Gamepad("Lark"), choose: false);
        var page = await OpenAsync(_id);
        var rows = Rows(page, "gamepad");

        Tap(rows[1].Menu, "Delete");
        Assert.Equal(("Delete “Lark”?", "This cannot be undone."), (page.Question!.Title, page.Question.Text));
        page.Question.No.Execute(null);
        Assert.Null(page.Question);
        Tap(rows[2].Menu, "Delete");
        Assert.Equal("It is shared: 1 title uses it.", page.Question!.Text);
        page.Question.No.Execute(null);
        Tap(rows[0].Menu, "Delete");
        Assert.Equal("This title then uses “Full screen”.", page.Question!.Text);
        page.Question.Yes.Execute(null);
        await page.Changed;

        Assert.Equal("Lark", Rows(page, "gamepad")[0].Name);
        Assert.Null((await _workspace.Device.LoadAsync(_id, Token)).Entry!.ControlPresets);
    }

    [Fact]
    public async Task TheCodeIsThatOfThePresetAndGoesToTheClipboard()
    {
        var page = await OpenAsync(_id);
        Tap(Rows(page, "keys")[^1].Menu, "Export code");
        var code = page.Code!;
        var text = ControlPresetCode.Write(ShippedPresets.Find(ShippedPresets.Shooter)!);
        Assert.Equal(("Shooter", text), (code.Title, code.Text));
        Assert.StartsWith($"{text.Length} characters.", code.About, StringComparison.Ordinal);

        code.Copy.Command.Execute(null);

        Assert.Equal((text, "Copied"), (_clipboard.Text, code.Copy.Text));
        code.Close.Execute(null);
        Assert.Null(page.Code);
    }

    [Fact]
    public async Task AGoodCodeShowsItsMacrosAndCanBeUsed()
    {
        var page = await OpenAsync(_id);
        Tap(page.Add, "Import a code");
        var sheet = page.Import!;
        var preset = ShippedPresets.Find(ShippedPresets.Shooter)! with
        {
            Name = "Heron",
            Macros =
            [
                new ControlMacro(
                    "Run",
                    MacroPlay.Once,
                    [
                        MacroStep.Down(ControlAction.Key(0xe1)),
                        MacroStep.Tap(ControlAction.Key(0x1a)),
                        MacroStep.Wait(200),
                        MacroStep.Up(ControlAction.Key(0xe1)),
                    ]),
                new ControlMacro("Dig", MacroPlay.WhileHeld, [MacroStep.Tap(ControlAction.Key(0x1a)), MacroStep.Wait(100)]),
                new ControlMacro("Walk", MacroPlay.UntilNextTouch, [MacroStep.Tap(ControlAction.Key(0x1a))]),
            ],
        };

        sheet.Text = $"Try this: {ControlPresetCode.Write(preset)}";

        Assert.Equal(("Heron", string.Empty), (sheet.Name, sheet.Problem));

        // Each name stands between the two characters that keep one from right to left from turning its line around.
        const char From = (char)0x2068, To = (char)0x2069;
        Assert.Equal(
            [
                $"{From}Run{To} (once): hold Shift → W → wait 200 ms → let go of Shift",
                $"{From}Dig{To} (again and again while held): W → wait 100 ms",
                $"{From}Walk{To} (again and again until the next touch): W",
            ],
            sheet.Macros);
        Assert.StartsWith("Keyboard and mouse controls · ", sheet.About, StringComparison.Ordinal);
        Assert.Contains("3 macros", sheet.About, StringComparison.Ordinal);
        Assert.Equal("Use for “Orchard”", sheet.Use!.Text);
        sheet.Use.Command.Execute(null);
        await page.Changed;
        Assert.Null(page.Import);
        var row = Rows(page, "keys")[0];
        Assert.Equal(("Heron", true), (row.Name, row.IsChosen));
    }

    [Fact]
    public async Task AGoodCodeCanBeKeptWithoutAUse()
    {
        var page = await OpenAsync(_id);
        Tap(page.Add, "Import a code");
        page.Import!.Text = ControlPresetCode.Write(Gamepad("Heron"));

        page.Import.Keep!.Command.Execute(null);
        await page.Changed;

        Assert.Null(page.Import);
        var rows = Rows(page, "gamepad");
        Assert.Equal(("Heron", false), (rows[0].Name, rows[0].IsChosen));
        Assert.Equal("Full screen", Assert.Single(rows, row => row.IsChosen).Name);
        Assert.Null((await _workspace.Device.LoadAsync(_id, Token)).Entry?.ControlPresets);
    }

    // The sheet is on the screen for a moment longer, and a finger can tap twice.
    [Fact]
    public async Task ASheetAddsItsPresetOnce()
    {
        var page = await OpenAsync(_id);
        Tap(page.Add, "Import a code");
        var sheet = page.Import!;
        sheet.Text = ControlPresetCode.Write(Gamepad("Heron"));

        sheet.Use!.Command.Execute(null);
        sheet.Use.Command.Execute(null);
        sheet.Keep!.Command.Execute(null);
        await page.Changed;

        var rows = Rows(page, "gamepad").Where(row => row.Name.StartsWith("Heron", StringComparison.Ordinal));
        Assert.Equal(["Heron"], rows.Select(row => row.Name));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("hello", "There is no code of a preset in this text.")]
    [InlineData("PP1-zz123", "A part of the code is missing or changed. Copy the whole code again.")]
    [InlineData("PP3-0A123456789", "A newer version of Paneport made this code. Update the app to use it.")]
    public async Task ATextWithoutAPresetSaysWhy(string text, string problem)
    {
        var page = await OpenAsync(_id);
        Tap(page.Add, "Import a code");

        page.Import!.Text = text;

        Assert.Equal((problem, null, null, null), (page.Import.Problem, page.Import.Preset, page.Import.Use, page.Import.Keep));
    }

    [Fact]
    public async Task ATooLongTextIsRefusedWhole()
    {
        var page = await OpenAsync(_id);
        Tap(page.Add, "Import a code");

        page.Import!.Text = ControlPresetCode.Write(Gamepad("Kite")) + new string(' ', ControlPresetCode.MaxTextLength);

        Assert.Equal(
            ("The text is too long to be a code.", ControlPresetCode.MaxTextLength, null),
            (page.Import.Problem, page.Import.Text.Length, page.Import.Preset));
    }

    [Fact]
    public async Task AChangeThatCannotBeKeptIsSaid()
    {
        var page = await OpenAsync(null);
        _workspace.UserDefaults.SaveFailure = new IOException("The test fails.");

        await RunAsync(page, Rows(page, "keys")[1].Menu, "Use as default");

        Assert.Equal("The change could not be saved.", page.Groups[^1].Footer);
        Assert.True(Rows(page, "keys")[0].IsChosen);
    }

    [Fact]
    public async Task AKindThatCannotBeKeptIsShownAsBefore()
    {
        var page = await OpenAsync(null);
        var kind = Assert.IsType<ChoiceRowViewModel>(page.Groups[0].Rows[0]);
        var before = kind.Chosen;

        // As iOS's segments, which show what was tapped until the row raises an event.
        var segments = 1 - before;
        kind.PropertyChanged += (_, _) => segments = kind.Chosen;
        _workspace.UserDefaults.SaveFailure = new IOException("The test fails.");
        kind.Choose(segments);
        await page.Changed;

        Assert.Equal("The change could not be saved.", page.Groups[^1].Footer);
        Assert.Equal((before, before), (kind.Chosen, segments));
    }

    [Fact]
    public async Task TheTitlesSettingsHaveACardOfThePresetInUse()
    {
        var navigator = new Core.Tests.FakeNavigator();
        var settings = TitleSettings(navigator);
        await settings.LoadAsync(Token);
        var card = settings.Presets!;
        Assert.Equal(("Presets", "Full screen", "Gamepad controls"), (card.Name, card.Value, card.Kind));
        Assert.Equal(ShippedPresets.FullScreen, ShippedPresets.Names.Single(
            name => ShippedPresets.Find(name)!.Name == card.Preset!.Name));
        Assert.False(settings.CanReset);

        await _library.ChooseAndUseAsync(_id, "trackpad");
        await settings.LoadAsync(Token);

        Assert.Equal(("Trackpad", "Keyboard and mouse controls"), (card.Value, card.Kind));
        Assert.Equal("Trackpad", card.Preset!.Name);
        Assert.True(settings.CanReset);
        Assert.Null(new TitleSettingsViewModel(_id, "Orchard", _workspace.Compat, 60, null, navigator, _log).Presets);
    }

    // The picture is drawn from the object, which a reading that finds the same must therefore keep.
    // C-0008 section 7: the shape of a preset goes before the title's own, and the row of that says so.
    [Fact]
    public async Task TheShapeOfThePictureIsThePresetsWhereItNamesOne()
    {
        var navigator = new Core.Tests.FakeNavigator();
        var settings = TitleSettings(navigator);
        await settings.LoadAsync(Token);
        var row = settings.Rows.Single(row => row.Name == "Aspect ratio");
        Assert.Equal(("Fill the screen", true), (row.Value, row.CanChange));

        var framed = Gamepad("Kite") with
        {
            Picture = new() { IsBesideControls = true, Frame = new(PictureShape.Ratio3x4, 81, 500, 1000) },
        };
        await _library.AddAsync(_id, framed, choose: true);
        await settings.LoadAsync(Token);
        Assert.Equal(("Set by the control preset", false), (row.Value, row.CanChange));

        // A start with the controls hidden leaves the preset's picture out, so the title's shape counts then.
        var controls = settings.Rows.Single(row => row.Name == "On-screen controls");
        Tap(controls.Menu, "Hidden");
        await settings.Graphics.Saved;
        Assert.Equal(("Hidden", "Fill the screen", true), (controls.Value, row.Value, row.CanChange));
        Tap(controls.Menu, "Shown");
        await settings.Graphics.Saved;
        Assert.Equal(("Shown", "Set by the control preset", false), (controls.Value, row.Value, row.CanChange));

        await _library.ChooseAndUseAsync(_id, ShippedPresets.BesidePicture);
        await settings.LoadAsync(Token);
        Assert.Equal(("Fill the screen", true), (row.Value, row.CanChange));
    }

    [Fact]
    public async Task ThePresetOfTheCardStaysTheSameObjectWhileItReadsTheSame()
    {
        await _workspace.Presets.SaveAsync(new OwnPreset("own-kite", _id, Gamepad("Kite")), Token);
        await _library.ChooseAsync(_id, "own-kite");
        var settings = TitleSettings(new Core.Tests.FakeNavigator());
        await settings.LoadAsync(Token);
        var card = settings.Presets!;
        var first = card.Preset;

        await settings.LoadAsync(Token);

        Assert.Same(first, card.Preset);

        await _workspace.Presets.SaveAsync(new OwnPreset("own-kite", _id, Gamepad("Kite") with { Size = 120 }), Token);
        await settings.LoadAsync(Token);

        Assert.NotSame(first, card.Preset);
        Assert.Equal(120, card.Preset!.Size);
    }

    [Fact]
    public async Task TheCardIsEmptyWhenTheSettingsCannotBeRead()
    {
        await _library.ChooseAndUseAsync(_id, "halves");
        var settings = TitleSettings(new Core.Tests.FakeNavigator());
        await settings.LoadAsync(Token);
        Assert.Equal("Left and right half", settings.Presets!.Value);
        var file = Assert.Single(Directory.GetFiles(
            _workspace.Storage.PathOf(StorageLayout.Compat), "steam-*.json", SearchOption.AllDirectories));
        File.Delete(file);
        Directory.CreateDirectory(file);

        await settings.LoadAsync(Token);

        Assert.Equal((null, "", ""), (settings.Presets.Preset, settings.Presets.Value, settings.Presets.Kind));
    }

    [Fact]
    public async Task TheCardOfATitleOpensThePageOfItsPresets()
    {
        var navigator = new Core.Tests.FakeNavigator();
        var settings = TitleSettings(navigator);
        await settings.LoadAsync(Token);

        await ((IAsyncRelayCommand)settings.Presets!.Open).ExecuteAsync(null);

        Assert.IsType<PresetsPageViewModel>(Assert.Single(navigator.Pushed));
    }

    [Fact]
    public async Task TheDefaultsHaveTheCardBetweenTheControlsAndTheAdvancedSettings()
    {
        var navigator = new Core.Tests.FakeNavigator();
        var page = new DefaultsPageViewModel(
            _workspace.UserDefaults, new FakeSettingsStore(), 120, null, navigator, _log, _pages);
        page.NotifyShown();
        await page.LoadAsync(Token);

        Assert.Equal(["picture", "controls", "presets", "advanced"], page.Groups.Select(group => group.Key));
        var group = page.Groups[2];
        var card = Assert.IsType<PresetCardViewModel>(Assert.Single(group.Rows));
        Assert.Equal(("Presets", "Presets", "Full screen"), (group.Header, card.Name, card.Value));
        Assert.Equal("Gamepad controls", card.Kind);

        await ((IAsyncRelayCommand)card.Open).ExecuteAsync(null);

        Assert.IsType<PresetsPageViewModel>(Assert.Single(navigator.Pushed));
    }

    // A title with another preset still takes the aspect ratio of the defaults, so its row stays and the note names the
    // titles for which it does nothing.
    [Fact]
    public async Task TheDefaultsSayWhereTheirPresetGivesThePictureItsShape()
    {
        const string Note = "Games with the default control preset take the picture's shape from it";
        var framed = Gamepad("Kite") with
        {
            Picture = new() { IsBesideControls = true, Frame = new(PictureShape.Ratio3x4, 81, 500, 1000) },
        };
        await _library.AddAsync(null, framed, choose: true);
        var page = new DefaultsPageViewModel(
            _workspace.UserDefaults, new FakeSettingsStore(), 120, null, new Core.Tests.FakeNavigator(), _log, _pages);
        page.NotifyShown();
        await page.LoadAsync(Token);

        Assert.Contains(Note, page.Groups[0].Footer, StringComparison.Ordinal);
        var controls = page.Groups[1].Rows.OfType<SettingRowViewModel>().Single(row => row.Name == "On-screen controls");
        Tap(controls.Menu, "Hidden");
        await page.Saved;
        Assert.DoesNotContain(Note, page.Groups[0].Footer, StringComparison.Ordinal);
    }

    private static ControlPreset Gamepad(string name) =>
        ShippedPresets.Find(ShippedPresets.FullScreen)! with { Name = name };

    private static List<PresetRowViewModel> Rows(PresetsPageViewModel page, string key) =>
        [.. page.Groups.Single(group => group.Key == key).Rows.Cast<PresetRowViewModel>()];

    private static IEnumerable<string> Texts(IReadOnlyList<IReadOnlyList<ShelfMenuItem>> menu) =>
        menu.SelectMany(section => section).Select(item => item.Text);

    private static void Tap(IReadOnlyList<IReadOnlyList<ShelfMenuItem>> menu, string text) =>
        menu.SelectMany(section => section).Single(item => item.Text == text).Command.Execute(null);

    private static async Task RunAsync(
        PresetsPageViewModel page, IReadOnlyList<IReadOnlyList<ShelfMenuItem>> menu, string text)
    {
        Tap(menu, text);
        await page.Changed;
    }

    private TitleSettingsViewModel TitleSettings(Core.Tests.FakeNavigator navigator) =>
        new(_id, "Orchard", _workspace.Compat, 60, null, navigator, _log, _pages);

    private async Task<PresetsPageViewModel> OpenAsync(TitleId? place)
    {
        var page = _pages.Open(place, "Orchard", _log);
        page.NotifyShown();
        await page.LoadAsync(Token);
        return page;
    }

    private sealed class Clipboard : ITextClipboard
    {
        public string? Text { get; private set; }

        public void Copy(string text) => Text = text;
    }
}
