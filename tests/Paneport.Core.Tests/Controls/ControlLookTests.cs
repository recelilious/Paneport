// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Controls;

// docs/design/control-presets.md section 10: what stands on a control.
public sealed class ControlLookTests
{
    private static readonly ControlAction s_a = ControlAction.Pad(PadPart.A);
    private static readonly ControlAction s_space = ControlAction.Key(0x2c);

    [Fact]
    public void AControlOfTheGamepadShowsItsOwnFace()
    {
        Assert.Equal(new ControlLook(ControlSign.None, "A"), Of(ControlFace.A, s_a));
        Assert.Equal(new ControlLook(ControlSign.None, "RT"), Of(ControlFace.RightTrigger, ControlAction.Pad(PadPart.RightTrigger)));
        Assert.Equal(new ControlLook(ControlSign.View, string.Empty), Of(ControlFace.View, ControlAction.Pad(PadPart.View)));
        Assert.Equal(new ControlLook(ControlSign.None, "Map"), Of(ControlFace.View, ControlAction.Pad(PadPart.View), "Map"));
        Assert.Equal(new ControlLook(ControlSign.None, string.Empty), Of(ControlFace.LeftStick, ControlAction.Pad(PadPart.LeftStick)));
        Assert.Equal(new ControlLook(ControlSign.None, string.Empty), Of(ControlFace.DPad, ControlAction.Pad(PadPart.DPad)));
    }

    [Fact]
    public void AControlOfTheGamepadThatSendsSomethingElseSaysWhat()
    {
        Assert.Equal(new ControlLook(ControlSign.None, "A", "Space"), Of(ControlFace.A, s_space));
        Assert.Equal(new ControlLook(ControlSign.None, "Jump", "Space"), Of(ControlFace.A, s_space, "Jump"));
        Assert.Equal(new ControlLook(ControlSign.None, "A", "B"), Of(ControlFace.A, ControlAction.Pad(PadPart.B)));
        Assert.Equal(new ControlLook(ControlSign.None, "A", "Off"), Of(ControlFace.A, ControlAction.None));
        Assert.Equal(new ControlLook(ControlSign.Menu, string.Empty, "Esc"), Of(ControlFace.Menu, ControlAction.Key(0x29)));
        Assert.Equal(new ControlLook(ControlSign.None, "WASD"), Of(ControlFace.LeftStick, ControlAction.Directions(DirectionKeys.Wasd)));
        Assert.Equal(new ControlLook(ControlSign.None, "Mouse"), Of(ControlFace.RightStick, ControlAction.Mouse(MousePart.Move)));
        Assert.Equal(new ControlLook(ControlSign.None, "1234"), Of(ControlFace.DPad, ControlAction.Directions(DirectionKeys.Digits)));
        Assert.Equal(new ControlLook(ControlSign.None, "WDSA"), Of(ControlFace.DPad, ControlAction.Directions(DirectionKeys.Wasd)));
    }

    [Fact]
    public void AKeyShowsItsNameAndBelowTheWordOfTheUserWhatItSends()
    {
        Assert.Equal(new ControlLook(ControlSign.None, "Space"), Of(ControlFace.Key, s_space));
        Assert.Equal(new ControlLook(ControlSign.None, "Jump", "Space"), Of(ControlFace.Key, s_space, "Jump"));
        Assert.Equal(new ControlLook(ControlSign.None, "Pad A"), Of(ControlFace.Key, s_a));
        Assert.Equal(new ControlLook(ControlSign.None, "Menu"), Of(ControlFace.Blank, ControlAction.App(AppControl.Menu)));
    }

    [Fact]
    public void ADirectionOfTheGamepadIsAnArrowThatSaysWhereItIs()
    {
        var up = ControlAction.Pad(PadPart.DPadUp);
        Assert.Equal(new ControlLook(ControlSign.None, "\u2191", "D-pad"), Of(ControlFace.Blank, up));
        Assert.Equal(new ControlLook(ControlSign.None, "Go", "D-pad \u2191"), Of(ControlFace.Key, up, "Go"));
        Assert.Equal(new ControlLook(ControlSign.None, "A", "D-pad \u2191"), Of(ControlFace.A, up));
    }

    [Fact]
    public void TheMouseTheKeyboardAndAMacroHaveASign()
    {
        Assert.Equal(new ControlLook(ControlSign.LeftButton, string.Empty), Of(ControlFace.MouseButton, ControlAction.Mouse(MousePart.Left)));
        Assert.Equal(new ControlLook(ControlSign.RightButton, "Aim"), Of(ControlFace.MouseButton, ControlAction.Mouse(MousePart.Right), "Aim"));
        Assert.Equal(new ControlLook(ControlSign.Mouse, "Side 1"), Of(ControlFace.MouseButton, ControlAction.Mouse(MousePart.Extra1)));
        Assert.Equal(new ControlLook(ControlSign.Keyboard, string.Empty), Of(ControlFace.Blank, ControlAction.App(AppControl.Keyboard)));
        Assert.Equal(new ControlLook(ControlSign.Macro, "Combo"), Of(ControlFace.Blank, ControlAction.Macro(0)));
        Assert.Equal(new ControlLook(ControlSign.Macro, "Go"), Of(ControlFace.Blank, ControlAction.Macro(0), "Go"));
    }

    // A control that says nothing of itself could be told from its neighbours by its place alone.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryShippedControlSaysWhatItIs(bool chinese)
    {
        using var language = chinese ? EnglishTexts.Chinese() : null;
        foreach (var preset in ShippedPresets.Names.Select(name => ShippedPresets.Find(name)!))
        {
            foreach (var control in preset.Controls.Where(
                control => !control.Face.IsStick() && control.Face is not (ControlFace.DPad or ControlFace.Wheel)))
            {
                var look = ControlLook.Of(control, preset);

                Assert.True(look.Sign != ControlSign.None || look.Word.Length > 0, $"{preset.Name}: {control.Face}");
            }
        }
    }

    [Fact]
    public void EveryKeyHasAShortName()
    {
        for (var usage = 0; usage <= 0xe7; usage++)
        {
            if (InputNames.OfKey((uint)usage) is not null)
            {
                Assert.InRange(Of(ControlFace.Key, ControlAction.Key(usage)).Word.Length, 1, 5);
            }
        }

        Assert.Equal("[", Of(ControlFace.Key, ControlAction.Key(47)).Word);
        Assert.Equal("/", Of(ControlFace.Key, ControlAction.Key(56)).Word);
        Assert.Equal("Num 1", Of(ControlFace.Key, ControlAction.Key(89)).Word);
        Assert.Equal("Num .", Of(ControlFace.Key, ControlAction.Key(99)).Word);
    }

    private static ControlLook Of(ControlFace face, ControlAction action, string? label = null)
    {
        var control = new PresetControl(face, ControlAnchor.BottomLeft, 100, 100, action) { Label = label };
        return ControlLook.Of(control, TestPresets.With(control) with { Macros = [new("Combo", MacroPlay.Once, [])] });
    }
}
