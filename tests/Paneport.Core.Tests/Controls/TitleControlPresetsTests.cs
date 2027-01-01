// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Library;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Controls;

// Which presets a title uses, from the names that its settings give (C-0008 sections 1, 2 and 7).
public sealed class TitleControlPresetsTests : IDisposable
{
    private static readonly TitleId s_orchard = TitleId.Local("copper-orchard");

    private readonly TemporaryFolder _folder = new();
    private readonly ControlPresetStore _store;

    public TitleControlPresetsTests() => _store = new(_folder.Path, new PhysicalFileSystem(), new RecordingLog());

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    // What the input takes. Where a finger has to be the mouse, beside the switch and where it is always the mouse, a
    // mouse that is off points and clicks, with the preset's other values.
    [Theory]
    [InlineData(MouseMovement.Trackpad, false, false, false, MouseMovement.Trackpad)]
    [InlineData(MouseMovement.Trackpad, true, false, false, MouseMovement.Trackpad)]
    [InlineData(MouseMovement.Trackpad, true, true, false, MouseMovement.Off)]
    [InlineData(MouseMovement.Trackpad, true, true, true, MouseMovement.Trackpad)]
    [InlineData(MouseMovement.Off, true, false, false, MouseMovement.Direct)]
    [InlineData(MouseMovement.Off, false, true, false, MouseMovement.Off)]
    [InlineData(MouseMovement.Off, false, false, true, MouseMovement.Direct)]
    [InlineData(MouseMovement.Off, true, true, true, MouseMovement.Direct)]
    public void TheTouchMouseIsThePresetsUnlessTheSwitchCounts(
        MouseMovement movement, bool hasSwitch, bool isDisabled, bool isAlwaysMouse, MouseMovement expected)
    {
        var clicks = movement == MouseMovement.Off ? MouseClicks.ControlsOnly : MouseClicks.Fingers;
        var preset = ShippedPresets.Find(ShippedPresets.FullScreen)! with
        {
            Mouse = new PresetMouse { Movement = movement, Clicks = clicks, WheelFollowsFinger = false },
        };

        var mouse = preset.TouchMouseFor(hasSwitch, isDisabled, isAlwaysMouse);

        Assert.Equal((expected, false), (mouse.Movement, mouse.WheelFollowsFinger));
        if (movement == MouseMovement.Off && expected == MouseMovement.Direct)
        {
            Assert.Equal(MouseClicks.TapAndHold, mouse.Clicks);
        }
    }

    // Buttons on the screen are away, or send a gamepad, where a finger always has to be the mouse, so that it has to
    // click by itself there and only there.
    [Theory]
    [InlineData(MouseMovement.Direct, true, MouseClicks.TapAndHold)]
    [InlineData(MouseMovement.Trackpad, true, MouseClicks.TapAndHold)]
    [InlineData(MouseMovement.Look, true, MouseClicks.TapAndHold)]
    [InlineData(MouseMovement.Look, false, MouseClicks.ControlsOnly)]
    public void AMouseThatOnlyButtonsClickIsClickedByTapsWhereAFingerHasToBeIt(
        MouseMovement movement, bool isAlwaysMouse, MouseClicks expected)
    {
        var preset = ShippedPresets.Find(ShippedPresets.Shooter)! with
        {
            Mouse = new PresetMouse { Movement = movement, Clicks = MouseClicks.ControlsOnly },
        };

        var mouse = preset.TouchMouseFor(hasSwitch: false, isDisabled: false, isAlwaysMouse);

        Assert.Equal((movement, expected, true), (mouse.Movement, mouse.Clicks, mouse.ClicksFit));
    }

    [Fact]
    public async Task WithoutASettingTheShippedOnesApply()
    {
        var presets = await FindAsync(EffectiveControlPresets.Default);

        Assert.Equal(ControlPresetKind.Gamepad, presets.Kind);
        Assert.Equal(
            (ShippedPresets.FullScreen, ShippedPresets.Direct), (presets.Gamepad.Name, presets.KeyboardMouse.Name));
        Assert.Same(presets.Gamepad, presets.Of(ControlPresetKind.Gamepad));
        Assert.Same(presets.KeyboardMouse, presets.Of(ControlPresetKind.KeyboardMouse));
    }

    [Fact]
    public async Task TheSettingsNameAPresetOfEachKindAndTheKindInUse()
    {
        var own = await SaveAsync(s_orchard, "Mine", ControlPresetKind.KeyboardMouse);
        var presets = await FindAsync(new()
        {
            Kind = ControlPresetKind.KeyboardMouse,
            Gamepad = new() { Names = [ShippedPresets.BesidePicture], TouchMouse = true },
            KeyboardMouse = new() { Names = [own, ShippedPresets.Shooter] },
        });

        Assert.Equal(ControlPresetKind.KeyboardMouse, presets.Kind);
        Assert.Equal((ShippedPresets.BesidePicture, true), (presets.Gamepad.Name, presets.Gamepad.TouchMouse));
        Assert.Equal((own, "Mine", false), (presets.KeyboardMouse.Name, presets.KeyboardMouse.Preset.Name, presets.KeyboardMouse.TouchMouse));
    }

    // A preset that is missing, damaged, another title's or of the other kind counts as not set.
    [Fact]
    public async Task ANameWithoutAPresetForTheTitleGivesWayToTheNext()
    {
        var foreign = await SaveAsync(TitleId.Local("quiet-harbor"), "Foreign", ControlPresetKind.Gamepad);
        var keys = await SaveAsync(s_orchard, "Keys", ControlPresetKind.KeyboardMouse);
        var damaged = await SaveAsync(s_orchard, "Damaged", ControlPresetKind.Gamepad);
        await File.WriteAllTextAsync(
            Directory.GetFiles(_folder.Path, damaged + "*", SearchOption.AllDirectories).Single(), "PP1-0", Token);
        var shared = await SaveAsync(null, "Shared", ControlPresetKind.Gamepad);
        string[] without = [ControlPresetNames.NewOwn(), foreign, keys, damaged, ShippedPresets.Shooter, "not-shipped"];

        foreach (var name in without)
        {
            Assert.Equal(shared, (await FindAsync(gamepad(name, shared))).Gamepad.Name);
            Assert.Equal(ShippedPresets.FullScreen, (await FindAsync(gamepad(name))).Gamepad.Name);
        }

        Assert.Equal(shared, (await FindAsync(gamepad([.. without, shared, ShippedPresets.BesidePicture]))).Gamepad.Name);

        static EffectiveControlPresets gamepad(params string[] names) => new() { Gamepad = new() { Names = names } };
    }

    // The switch of the mouse by touch counts only while the gamepad is all that the controls send.
    [Theory]
    [InlineData(ShippedPresets.FullScreen, false, false)]
    [InlineData(ShippedPresets.FullScreen, true, true)]
    [InlineData(ShippedPresets.ToKeyboardMouse, false, true)]
    [InlineData(ShippedPresets.Direct, false, true)]
    public void ATouchIsTheMouseUnlessTheUserTurnedItOffBesideAGamepadAlone(string name, bool touchMouse, bool isMouse) =>
        Assert.Equal(isMouse, new UsedControlPreset(name, ShippedPresets.Find(name)!, touchMouse).TouchIsMouse);

    [Fact]
    public void ATouchIsNotTheMouseWhereThePresetTurnsItOff()
    {
        var off = ShippedPresets.Find(ShippedPresets.Direct)! with
        {
            Mouse = new() { Movement = MouseMovement.Off, Clicks = MouseClicks.ControlsOnly },
        };

        Assert.False(new UsedControlPreset("own-1", off, TouchMouse: true).TouchIsMouse);
    }

    private Task<TitleControlPresets> FindAsync(EffectiveControlPresets settings) =>
        TitleControlPresets.FindAsync(s_orchard, settings, _store, Token);

    private async Task<string> SaveAsync(TitleId? title, string name, ControlPresetKind kind)
    {
        var id = ControlPresetNames.NewOwn();
        await _store.SaveAsync(new(id, title, new ControlPreset(name, kind)), Token);
        return id;
    }
}
