// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Sessions;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Controls;

public sealed class ShippedPresetsTests
{
    public static TheoryData<string> Names { get; } = [.. ShippedPresets.Names];

    // A name on a control is at most five characters in both languages, so both are checked.
    [Theory]
    [MemberData(nameof(Names))]
    public void EachKeepsTheLimitsInBothLanguages(string name)
    {
        var english = ShippedPresets.Find(name)!;
        ControlPreset chinese;
        using (EnglishTexts.Chinese())
        {
            chinese = ShippedPresets.Find(name)!;
        }

        Assert.Null(ControlPresetRules.BrokenBy(english));
        Assert.Null(ControlPresetRules.BrokenBy(chinese));
        Assert.NotEqual(english.Name, chinese.Name);
        Assert.Equal(english.Kind, chinese.Kind);
    }

    // A setting on a phone holds the name, so one that was released stays, with its kind.
    [Fact]
    public void TheNamesStayAsTheyAre() => Assert.Equal(
        [
            ("full-screen", ControlPresetKind.Gamepad),
            ("beside-picture", ControlPresetKind.Gamepad),
            ("to-keyboard-mouse", ControlPresetKind.Gamepad),
            ("direct", ControlPresetKind.KeyboardMouse),
            ("trackpad", ControlPresetKind.KeyboardMouse),
            ("halves", ControlPresetKind.KeyboardMouse),
            ("shooter", ControlPresetKind.KeyboardMouse),
        ],
        ShippedPresets.Names.Select(name => (name, ShippedPresets.Find(name)!.Kind)));

    // Reviewed entries name them, so a name has the form of one and is no id of the user's own.
    [Fact]
    public void EachHasANameOfItsOwnThatASettingCanHold()
    {
        Assert.Equal(ShippedPresets.Names.Count, ShippedPresets.Names.Distinct(StringComparer.Ordinal).Count());
        Assert.All(ShippedPresets.Names, name => Assert.True(ControlPresetNames.IsName(name)));
        Assert.All(ShippedPresets.Names, name => Assert.False(ControlPresetNames.IsOwn(name)));
        Assert.Null(ShippedPresets.Find("no-such-preset"));
        Assert.Null(ShippedPresets.Find(ControlPresetNames.NewOwn()));
    }

    [Fact]
    public void EachKindHasOneToFallBackOn() => Assert.All(
        Enum.GetValues<ControlPresetKind>(),
        kind => Assert.Equal(kind, ShippedPresets.Find(ShippedPresets.FallbackOf(kind))!.Kind));

    // On the two target phones, whose screens have three pixels to a point.
    [Theory]
    [InlineData(874, 402)]
    [InlineData(956, 440)]
    public void NoControlBesideThePictureHasItsMiddleOnIt(double width, double height)
    {
        var preset = ShippedPresets.Find(ShippedPresets.BesidePicture)!;
        var picture = PictureArea.Of(ScreenPixels.Of(width, height, 3), AspectRatio.Ratio16x9, preset.Picture);
        var places = new ControlPlaces(preset, width, height, 62, 0, 62, 21);

        Assert.All(places.All, place => Assert.False(
            place.X * 3 >= picture.X && place.X * 3 <= picture.X + picture.Width
                && place.Y * 3 >= picture.Y && place.Y * 3 <= picture.Y + picture.Height,
            $"{place} lies on {picture}"));
    }

    // The switch of the mouse by touch exists for the two gamepads alone. The third one sends keys and the mouse.
    [Fact]
    public void OnlyTheGamepadsSendTheGamepadAlone() => Assert.Equal(
        [ShippedPresets.FullScreen, ShippedPresets.BesidePicture],
        ShippedPresets.Names.Where(name => ShippedPresets.Find(name)!.SendsGamepadAlone));

    [Fact]
    public void AGamepadThatSendsKeysKeepsAllItsButtonsAndSendsNoneOfThem()
    {
        var gamepad = ShippedPresets.Find(ShippedPresets.FullScreen)!;
        var keys = ShippedPresets.Find(ShippedPresets.ToKeyboardMouse)!;

        Assert.Equal(gamepad.Controls.Select(control => control.Face), keys.Controls.Select(control => control.Face));
        Assert.Equal(15, gamepad.Controls.Select(control => control.Face).Distinct().Count());
        Assert.All(gamepad.Controls, control => Assert.Equal(control.Face.OwnAction(), control.Action));
        Assert.All(keys.Controls, control => Assert.True(
            control.Action.Kind is ControlActionKind.Key or ControlActionKind.Mouse or ControlActionKind.DirectionKeys));
    }

    // Without one, no game could be typed into with these, and the menu is always there.
    [Fact]
    public void EachPresetOfKeysOpensTheAppsKeyboard() => Assert.All(
        ShippedPresets.Names.Select(name => ShippedPresets.Find(name)!)
            .Where(preset => preset.Kind == ControlPresetKind.KeyboardMouse),
        preset => Assert.Contains(preset.Controls, control => control.Action == ControlAction.App(AppControl.Keyboard)));

    // The numbers of the faces and of the parts of a gamepad with the same names are one.
    [Fact]
    public void AFaceOfAGamepadSendsThePartWithItsName() => Assert.All(
        Enum.GetValues<ControlFace>().Where(face => face.BelongsTo(ControlPresetKind.Gamepad) && face != ControlFace.Blank),
        face => Assert.Equal(ControlAction.Pad(Enum.Parse<PadPart>($"{face}")), face.OwnAction()));
}
