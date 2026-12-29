// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Input;
using Xunit;

namespace Paneport.Core.Tests.Controls;

public sealed class ControlPlacesTests
{
    private static readonly PresetControl s_a = new(ControlFace.A, ControlAnchor.BottomLeft, 100, 50, default);

    [Theory]
    [InlineData(ControlAnchor.BottomLeft, 160, 330)]
    [InlineData(ControlAnchor.BottomRight, 730, 330)]
    [InlineData(ControlAnchor.BottomMiddle, 545, 330)]
    [InlineData(ControlAnchor.TopLeft, 160, 60)]
    [InlineData(ControlAnchor.TopRight, 730, 60)]
    [InlineData(ControlAnchor.TopMiddle, 545, 60)]
    public void APlaceCountsFromItsAnchorInTheSafeArea(ControlAnchor anchor, double x, double y)
    {
        var place = Places(s_a with { Anchor = anchor }).All[0];

        Assert.Equal((x, y), (place.X, place.Y));
    }

    [Fact]
    public void TheTwoSizesMultiply()
    {
        var preset = TestPresets.With(s_a with { Size = 150 }) with { Size = 80 };

        var place = new ControlPlaces(preset, 874, 402).All[0];

        Assert.Equal((62.4, 62.4), (Math.Round(place.Width, 9), Math.Round(place.Height, 9)));
        Assert.True(place.IsRound);
    }

    // A preset from a larger phone. Beside the camera there is room, and in the strip of the home bar there is none.
    [Theory]
    [InlineData(ControlAnchor.BottomRight, -100, 0, 100, 871 - 26, 399 - 26)]
    [InlineData(ControlAnchor.BottomRight, -100, 0, 50, 871 - 13, 380)]
    [InlineData(ControlAnchor.TopLeft, -512, 0, 100, 3 + 26, 3 + 26)]
    [InlineData(ControlAnchor.BottomLeft, 511, 511, 100, 571, 3 + 26)]
    [InlineData(ControlAnchor.BottomMiddle, 511, 511, 100, 871 - 26, 3 + 26)]
    public void AControlNeverStandsOutsideTheScreen(
        ControlAnchor anchor, int x, int y, int size, double left, double top)
    {
        var place = Places(s_a with { Anchor = anchor, X = x, Y = y, Size = size }).All[0];

        Assert.Equal((left, top), (place.X, place.Y));
    }

    // 44 points at least, also for a control that is drawn very small, and 5 points around one that is not.
    [Theory]
    [InlineData(ControlFace.A, 50, 21.9, true)]
    [InlineData(ControlFace.A, 50, 22.1, false)]
    [InlineData(ControlFace.A, 100, 30.9, true)]
    [InlineData(ControlFace.A, 100, 31.1, false)]
    public void AFingerFindsAControlALittleBesideIt(ControlFace face, int size, double beside, bool finds)
    {
        var places = Places(s_a with { Face = face, Size = size });
        var place = places.All[0];

        Assert.Equal(finds ? 0 : -1, places.At(place.X + beside, place.Y));
        Assert.Equal(finds ? 0 : -1, places.At(place.X, place.Y - beside));
    }

    // The corner of a round button is not on it, and that of a key is.
    [Theory]
    [InlineData(ControlFace.A, false)]
    [InlineData(ControlFace.Key, true)]
    public void ACornerCountsByTheShape(ControlFace face, bool finds)
    {
        var places = Places(s_a with { Face = face });
        var place = places.All[0];

        Assert.Equal(finds ? 0 : -1, places.At(place.X + 25, place.Y + 25));
    }

    [Fact]
    public void OfTwoControlsTheNearerOneCountsAndTheUpperOneAtTheSamePlace()
    {
        var places = Places(s_a, s_a with { X = 150 }, s_a with { X = 150 });
        var (first, second) = (places.All[0], places.All[1]);

        Assert.Equal(0, places.At(first.X + 24, first.Y));
        Assert.Equal(2, places.At(first.X + 26, first.Y));
        Assert.Equal(2, places.At(second.X, second.Y));
        Assert.Equal(-1, places.At(second.X, second.Y - 100));
    }

    // Each of the two is measured in its own size, so that a small button beside a large stick does not take the
    // stick's edge from it.
    [Theory]
    [InlineData(52, 0)]
    [InlineData(62, 1)]
    public void OfALargeAndASmallControlTheOneCountsWhoseMiddleIsNearerForItsSize(double beside, int found)
    {
        var places = Places(s_a with { Face = ControlFace.LeftStick, X = 200, Y = 150 }, s_a with { X = 280, Y = 150 });

        Assert.Equal(found, places.At(places.All[0].X + beside, places.All[0].Y));
    }

    // The table of control-presets.md section 8.
    [Theory]
    [InlineData(ControlFace.A, 52, 52)]
    [InlineData(ControlFace.B, 52, 52)]
    [InlineData(ControlFace.X, 52, 52)]
    [InlineData(ControlFace.Y, 52, 52)]
    [InlineData(ControlFace.LeftShoulder, 76, 40, false)]
    [InlineData(ControlFace.RightShoulder, 76, 40, false)]
    [InlineData(ControlFace.LeftTrigger, 76, 44, false)]
    [InlineData(ControlFace.RightTrigger, 76, 44, false)]
    [InlineData(ControlFace.LeftThumb, 38, 38)]
    [InlineData(ControlFace.RightThumb, 38, 38)]
    [InlineData(ControlFace.View, 36, 36)]
    [InlineData(ControlFace.Menu, 36, 36)]
    [InlineData(ControlFace.DPad, 112, 112)]
    [InlineData(ControlFace.LeftStick, 128, 128)]
    [InlineData(ControlFace.RightStick, 128, 128)]
    [InlineData(ControlFace.Stick, 128, 128)]
    [InlineData(ControlFace.MouseButton, 54, 54)]
    [InlineData(ControlFace.Wheel, 42, 104, false)]
    [InlineData(ControlFace.Blank, 54, 44, false)]
    public void EachFaceHasItsSize(ControlFace face, double width, double height, bool isRound = true)
    {
        var place = Places(s_a with { Face = face, X = 200, Y = 150 }).All[0];

        Assert.Equal((width, height, isRound), (place.Width, place.Height, place.IsRound));
    }

    // By the usage on the HID page 7.
    [Theory]
    [InlineData(0x1a, 46, 46)]
    [InlineData(0x28, 62, 46)]
    [InlineData(0x29, 54, 46)]
    [InlineData(0x2a, 84, 46)]
    [InlineData(0x2b, 56, 46)]
    [InlineData(0x2c, 104, 42)]
    [InlineData(0x39, 58, 46)]
    [InlineData(0xe0, 62, 46)]
    [InlineData(0xe1, 62, 46)]
    [InlineData(0xe2, 56, 46)]
    [InlineData(0xe4, 62, 46)]
    [InlineData(0xe5, 62, 46)]
    [InlineData(0xe6, 56, 46)]
    public void AKeyWithALongerWordIsWider(int usage, double width, double height)
    {
        var place = Places(s_a with { Face = ControlFace.Key, X = 200, Y = 150, Action = ControlAction.Key(usage) }).All[0];

        Assert.Equal((width, height), (place.Width, place.Height));
    }

    // On all four target devices (C-0001 section 2), which have two sizes. The place of the menu's button is free: the
    // upper right corner, or the middle of the upper edge above a smaller picture.
    [Theory]
    [InlineData(874, 402)]
    [InlineData(956, 440)]
    public void TheShippedPresetsFitTheScreensAndNothingLiesOverAnotherControl(double width, double height)
    {
        Assert.All(ShippedPresets.Names, name =>
        {
            var places = new ControlPlaces(ShippedPresets.Find(name)!, width, height, 62, 0, 62, 21);
            var menu = places.Preset.Picture.IsBesideControls
                ? new PadRect((width - OverGamePlaces.ButtonWidth) / 2, 6, OverGamePlaces.ButtonWidth, OverGamePlaces.ButtonHeight)
                : OverGamePlaces.MenuButton(width, 0, 62);
            for (var at = 0; at < places.All.Count; at++)
            {
                var (control, place) = (places.Preset.Controls[at], places.All[at]);
                Assert.True(IsWhereItSays(control, place, width, height), $"{name} {at}: moved to {place}");
                Assert.True(Gap(place, new(menu.Center.X, menu.Center.Y, menu.Width, menu.Height, false)) >= 0, $"{name} {at}: on the menu");
                for (var other = 0; other < at; other++)
                {
                    Assert.True(Gap(place, places.All[other]) >= 0, $"{name}: {other} and {at}");
                }
            }
        });
    }

    private static ControlPlaces Places(params PresetControl[] controls) =>
        new(TestPresets.With(controls), 874, 402, left: 60, top: 10, right: 44, bottom: 22);

    private static bool IsWhereItSays(PresetControl control, ControlPlace place, double width, double height)
    {
        var x = control.Anchor switch
        {
            ControlAnchor.BottomLeft or ControlAnchor.TopLeft => 62.0 + control.X,
            ControlAnchor.BottomRight or ControlAnchor.TopRight => width - 62 - control.X,
            _ => (width / 2) + control.X,
        };
        return place.X == x && place.Y == (control.Anchor < ControlAnchor.TopLeft ? height - 21 - control.Y : control.Y);
    }

    // What lies between two controls, by their shapes; below 0 they lie over each other.
    private static double Gap(ControlPlace one, ControlPlace other)
    {
        var (radius, otherRadius) = (one.IsRound ? one.Width / 2 : 0, other.IsRound ? other.Width / 2 : 0);
        var across = Math.Abs(one.X - other.X) - (one.IsRound ? 0 : one.Width / 2) - (other.IsRound ? 0 : other.Width / 2);
        var down = Math.Abs(one.Y - other.Y) - (one.IsRound ? 0 : one.Height / 2) - (other.IsRound ? 0 : other.Height / 2);
        return across < 0 && down < 0
            ? Math.Max(across, down) - radius - otherRadius
            : Math.Sqrt(Math.Pow(Math.Max(across, 0), 2) + Math.Pow(Math.Max(down, 0), 2)) - radius - otherRadius;
    }
}
