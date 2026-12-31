// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Tests.Controls;
using Xunit;

namespace Paneport.Core.Tests.Input;

/// <summary>The button of the menu over a game (<c>docs/design/control-presets.md</c> section 3).</summary>
public sealed class MenuButtonPlacesTests
{
    // Width, height, then the safe area's left, top, right and bottom, in points: the two sizes of the four target
    // devices (C-0001 section 2), lying and standing, and two screens without a notch.
    public static TheoryData<double, double, double, double, double, double> Screens() => new()
    {
        { 874, 402, 62, 0, 62, 21 },
        { 956, 440, 62, 0, 62, 21 },
        { 402, 874, 0, 62, 0, 34 },
        { 440, 956, 0, 62, 0, 34 },
        { 667, 375, 0, 0, 0, 0 },
        { 1133, 744, 0, 0, 0, 20 },
    };

    [Theory]
    [MemberData(nameof(Screens))]
    public void WithNothingInItsWayItStandsAtTheUpperEdge(
        double width, double height, double left, double top, double right, double bottom)
    {
        var places = new ControlPlaces(TestPresets.With(), width, height, left, top, right, bottom);

        var usual = MenuButtonPlaces.Of(places, areShown: true, isAbovePicture: false);
        var above = MenuButtonPlaces.Of(places, areShown: true, isAbovePicture: true);

        Assert.Equal(new PadRect(width - Math.Max(48, right + 8) - 48, top + 8, 48, 44), usual);
        Assert.Equal(new PadRect(((left + width - right) / 2) - 24, top + 6, 48, 44), above);
    }

    [Fact]
    public void AboveASmallerPictureItIsOnOneLineWithTheControlsBesideIt()
    {
        var places = Lying(ShippedPresets.Find(ShippedPresets.BesidePicture)!);

        var button = MenuButtonPlaces.Of(places, areShown: true, isAbovePicture: true);

        var beside = places.All.Where(place => Math.Abs(place.X - button.Center.X) is > 0 and < 100 && place.Y < 60);
        Assert.Equal([button.Center.Y, button.Center.Y], beside.Select(place => place.Y));
    }

    // The picture can be changed alone, and the sides can be swapped. Then the controls are not those that leave the
    // usual place free, and the button goes to another one of the upper edge, as it did before it could be moved.
    [Theory]
    [InlineData(874, 402)]
    [InlineData(956, 440)]
    public void NoTouchOnItMeansAControlOfAShippedPresetHoweverThatIsTurned(double width, double height)
    {
        List<string> elsewhere = [];
        foreach (var name in ShippedPresets.Names)
        {
            var editor = new ControlsEditor(ShippedPresets.Find(name)!);
            foreach (var sides in new[] { "", " swapped" })
            {
                var places = new ControlPlaces(editor.Preset, width, height, 62, 0, 62, 21);
                foreach (var isAbovePicture in new[] { false, true })
                {
                    var button = MenuButtonPlaces.Of(places, areShown: true, isAbovePicture);

                    for (var x = 0.0; x <= button.Width; x += 2)
                    {
                        for (var y = 0.0; y <= button.Height; y += 2)
                        {
                            Assert.True(
                                places.At(button.Left + x, button.Top + y) < 0,
                                $"{name}{sides}, above the picture {isAbovePicture}: {button} at {x}/{y}");
                        }
                    }

                    var place = NameOf(button, width);
                    if (place != (isAbovePicture ? "Middle" : "Right"))
                    {
                        elsewhere.Add($"{name}{sides}{(isAbovePicture ? " above" : "")}: {place}");
                    }
                }

                editor.Mirror();
            }
        }

        Assert.Equal(
            [
                "beside-picture: Middle",
                "beside-picture swapped: Middle",
                "direct swapped: Middle",
                "trackpad swapped: Middle",
                "halves swapped: Middle",
                "shooter above: Right",
                "shooter swapped: Left",
                "shooter swapped above: Left",
            ],
            elsewhere);
    }

    // Controls of the player's own, 54 by 44, near the usual places: one so far from the right edge of the safe area,
    // one so far beside its middle, and one so far from the left edge. Where all three are taken, the button stands
    // beside the first of them, 6 points away.
    [Theory]
    [InlineData(32, null, null, false, "Middle")]
    [InlineData(32, null, null, true, "Middle")]
    [InlineData(null, 0, null, false, "Right")]
    [InlineData(null, 0, null, true, "Right")]
    [InlineData(32, 40, null, false, "Left")]
    [InlineData(32, 40, null, true, "Left")]
    [InlineData(32, 0, 32, false, "at 756/58")]
    [InlineData(32, 0, 32, true, "at 413/58")]
    [InlineData(200, 200, 200, false, "Right")]
    [InlineData(200, 200, 200, true, "Middle")]
    public void ItGivesWayToTheControls(
        int? atTheRight, int? inTheMiddle, int? atTheLeft, bool isAbovePicture, string expected)
    {
        var places = Lying(TestPresets.With(
        [
            .. at(ControlAnchor.TopRight, atTheRight),
            .. at(ControlAnchor.TopMiddle, inTheMiddle),
            .. at(ControlAnchor.TopLeft, atTheLeft),
        ]));

        Assert.Equal(expected, NameOf(MenuButtonPlaces.Of(places, areShown: true, isAbovePicture), 874));
        Assert.Equal(
            isAbovePicture ? "Middle" : "Right",
            NameOf(MenuButtonPlaces.Of(places, areShown: false, isAbovePicture), 874));

        static PresetControl[] at(ControlAnchor anchor, int? across) =>
            across is { } x ? [new(ControlFace.Blank, anchor, x, 30, ControlAction.None)] : [];
    }

    [Theory]
    [InlineData(ControlAnchor.BottomLeft, 200, 150, 100)]
    [InlineData(ControlAnchor.BottomMiddle, -80, 30, 70)]
    [InlineData(ControlAnchor.TopRight, 40, 40, 150)]
    public void ItStandsWhereItWasPut(ControlAnchor anchor, int x, int y, int size)
    {
        var button = new PresetMenuButton { Spot = new(anchor, x, y), Size = size };
        var control = new PresetControl(ControlFace.Blank, anchor, x, y, ControlAction.None);

        var place = MenuButtonPlaces.Of(Lying(TestPresets.With() with { MenuButton = button }), true, false);

        // As a control would.
        var wanted = Lying(TestPresets.With(control)).All[0];
        Assert.Equal((wanted.X, wanted.Y), (place.Center.X, place.Center.Y));
        Assert.Equal((Math.Max(44, 48.0 * size / 100), Math.Max(44, 44.0 * size / 100)), (place.Width, place.Height));
    }

    // From a larger phone, or from somebody's code: the button stays on the screen and out of the corners.
    [Theory]
    [MemberData(nameof(Screens))]
    public void ItNeverLeavesTheSafeArea(
        double width, double height, double left, double top, double right, double bottom)
    {
        var safe = new PadRect(left, top, width - left - right, height - top - bottom);
        foreach (var anchor in Enum.GetValues<ControlAnchor>())
        {
            foreach (var (x, y) in new[] { (-512, 0), (511, 0), (-512, 511), (511, 511), (0, 0), (0, 511) })
            {
                var preset = TestPresets.With() with { MenuButton = new() { Spot = new(anchor, x, y), Size = 150 } };
                var place = MenuButtonPlaces.Of(
                    new ControlPlaces(preset, width, height, left, top, right, bottom), true, false);

                Assert.True(safe.Encloses(place), $"{anchor} {x}/{y}: {place}");
            }
        }
    }

    // The place is compared with that of a search that tries every second point of the screen.
    [Fact]
    public void ItFindsTheNearestFreePlace()
    {
        var full = 0;
        for (var seed = 0; seed < 120; seed++)
        {
            var random = new Random(seed);
            var places = Lying(TestPresets.With(
            [
                .. Enumerable.Range(0, random.Next(1, 34)).Select(_ => new PresetControl(
                    ControlFace.Blank,
                    (ControlAnchor)random.Next(6),
                    random.Next(-20, 380),
                    random.Next(0, 300),
                    ControlAction.None)
                {
                    Size = random.Next(80, 200),
                }),
            ]) with
            {
                MenuButton = new()
                {
                    Spot = new((ControlAnchor)random.Next(6), random.Next(0, 380), random.Next(0, 300)),
                    Size = random.Next(70, 151),
                },
            });

            var button = MenuButtonPlaces.Of(places, areShown: true, isAbovePicture: false);

            var (x, y) = places.Screen.PointOf(places.Preset.MenuButton.Spot!.Value);
            var nearest = Search(places, x, y, button.Width, button.Height);
            if (nearest is { } best)
            {
                Assert.True(IsFree(places, button), $"{seed}: {button} is not free");
                Assert.True(
                    Distance(button.Center, x, y) <= best + 0.01, $"{seed}: {button} is further away than {best}");
            }
            else
            {
                full++;
            }
        }

        // Most of the screens have room.
        Assert.InRange(full, 0, 40);
    }

    // Nothing but controls: the button lies on them, and stays where it can be seen.
    [Fact]
    public void WithoutRoomItLiesOnTheControlsInsideTheSafeArea()
    {
        var places = Lying(TestPresets.With(
        [
            .. from column in Enumerable.Range(0, 8)
               from row in Enumerable.Range(0, 5)
               select new PresetControl(
                   ControlFace.Blank, ControlAnchor.TopLeft, 40 + (column * 95), 40 + (row * 80), ControlAction.None)
               {
                   Size = 200,
               },
        ]));

        var button = MenuButtonPlaces.Of(places, areShown: true, isAbovePicture: false);

        Assert.False(IsFree(places, button));
        Assert.True(new PadRect(62, 0, 750, 381).Encloses(button), $"{button}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ItStandsBelowTheAppsKeyboardAtTheTop(bool isAbovePicture)
    {
        var places = Lying(TestPresets.With());
        var keyboard = OverGamePlaces.Keyboard(874, 402, 62, 0, 62, 21, KeyboardPage.Main, isAtTheTop: true).Whole;

        var button = MenuButtonPlaces.Of(places, areShown: true, isAbovePicture, keyboard);

        var usual = MenuButtonPlaces.Of(places, areShown: true, isAbovePicture);
        Assert.Equal((usual.Left, keyboard.Bottom + 8), (button.Left, button.Top));
    }

    // One that was put low gives way to the keyboard at the bottom, and is back when that goes.
    [Fact]
    public void ItGivesWayToTheAppsKeyboardAtTheBottom()
    {
        var places = Lying(TestPresets.With() with { MenuButton = new() { Spot = new(ControlAnchor.BottomLeft, 60, 40) } });
        var keyboard = OverGamePlaces.Keyboard(874, 402, 62, 0, 62, 21, KeyboardPage.Main, isAtTheTop: false).Whole;

        var button = MenuButtonPlaces.Of(places, areShown: true, isAbovePicture: false, keyboard);

        Assert.False(button.Overlaps(keyboard), $"{button} is on {keyboard}");
        Assert.Equal(keyboard.Top - 8, button.Bottom, 0.001);
    }

    private static ControlPlaces Lying(ControlPreset preset) => new(preset, 874, 402, 62, 0, 62, 21);

    private static string NameOf(PadRect button, double width) => (button.Top, button.Left) switch
    {
        (8, var left) when left == width - 118 => "Right",
        (6, var left) when left == (width / 2) - 24 => "Middle",
        (8, 70) => "Left",
        _ => $"at {button.Left}/{button.Top}",
    };

    private static bool IsFree(ControlPlaces places, PadRect button) => places.All.All(place =>
        Math.Abs(place.X - button.Center.X) >= ((place.Width + button.Width) / 2) + 6 - 0.001
        || Math.Abs(place.Y - button.Center.Y) >= ((place.Height + button.Height) / 2) + 6 - 0.001);

    private static double? Search(ControlPlaces places, double x, double y, double width, double height)
    {
        double? nearest = null;
        for (var column = 65 + (width / 2); column <= 809 - (width / 2); column += 2)
        {
            for (var row = 3 + (height / 2); row <= 378 - (height / 2); row += 2)
            {
                if (Distance(new(column, row), x, y) is var distance
                    && !(distance >= nearest)
                    && IsFree(places, new(column - (width / 2), row - (height / 2), width, height)))
                {
                    nearest = distance;
                }
            }
        }

        return nearest;
    }

    private static double Distance(PadPoint point, double x, double y) =>
        Math.Sqrt(((point.X - x) * (point.X - x)) + ((point.Y - y) * (point.Y - y)));
}
