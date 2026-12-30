// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Tests.Controls;
using Xunit;

namespace Paneport.Core.Tests.Input;

/// <summary>The menu button and the texts over a game (<c>docs/design/input.md</c> section 8).</summary>
public sealed class OverGamePlacesTests
{
    public static TheoryData<double, double, double, double, double, double> Screens() => new()
    {
        // Width, height, then the safe area's left, top, right and bottom, in points.
        { 874, 402, 62, 0, 62, 21 },
        { 956, 440, 62, 0, 62, 21 },
        { 667, 375, 0, 0, 0, 0 },
        { 1133, 744, 0, 0, 0, 20 },
    };

    [Theory]
    [MemberData(nameof(Screens))]
    public void NeitherTheButtonNorTheTextsCoverAControl(
        double width, double height, double left, double top, double right, double bottom)
    {
        var safe = new PadRect(left, top, width - left - right, height - top - bottom);
        var places = new PadLayoutFrame(PadLayout.Standard, width, height, left, top, right, bottom).Elements;
        var button = OverGamePlaces.MenuButton(width, top, right);
        var widest = OverGamePlaces.WidestTexts(width, left, right);
        var textsTop = top + OverGamePlaces.Edge;

        // As far down as a notice of two lines above the six lines of the developer mode.
        var texts = new PadRect(left + ((safe.Width - widest) / 2), textsTop, widest, (height * 0.38) - textsTop);

        Assert.True(safe.Encloses(button), $"The menu button {button} is not in {safe}");
        Assert.False(button.Overlaps(texts), $"The menu button {button} overlaps the texts {texts}");
        foreach (var (name, box) in new[] { ("texts", texts), ("menu button", button) })
        {
            foreach (var place in places)
            {
                Assert.False(box.Overlaps(place.Drawn), $"{name} {box} overlaps {place.Element.Id} {place.Drawn}");
                Assert.False(box.Overlaps(place.Hit), $"{name} {box} overlaps the hit area of {place.Element.Id} {place.Hit}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void NoControlShowsBesideTheMenuOnItsRight(
        double width, double height, double left, double top, double right, double bottom)
    {
        var places = new PadLayoutFrame(PadLayout.Standard, width, height, left, top, right, bottom).Elements;
        var end = width - OverGamePlaces.RightOfTheMenu(right);

        Assert.All(places, place => Assert.True(
            place.Drawn.Right <= end, $"{place.Element.Id} {place.Drawn} goes beyond the menu, which ends at {end}"));
        Assert.InRange(end, OverGamePlaces.MenuButton(width, top, right).Right, width);
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void TheButtonAboveAPictureStandsInTheMiddleOfTheSafeArea(
        double width, double height, double left, double top, double right, double bottom)
    {
        var safe = new PadRect(left, top, width - left - right, height - top - bottom);

        var button = OverGamePlaces.MenuButtonAbovePicture(width, left, top, right);

        Assert.True(safe.Encloses(button), $"The menu button {button} is not in {safe}");
        Assert.Equal((safe.Center.X, top + 8, 48.0, 44.0), (button.Center.X, button.Top, button.Width, button.Height));
        Assert.Equal(60, OverGamePlaces.TopOfTheTexts(8, MenuButtonPlace.Middle, width, height, left, top, right, []));
    }

    // What is drawn lies beside the button, and no finger on the button reaches a control.
    [Theory]
    [InlineData(874, 402)]
    [InlineData(956, 440)]
    public void TheButtonAboveAPictureCoversNoControlBesideIt(double width, double height)
    {
        var places = new ControlPlaces(
            ShippedPresets.Find(ShippedPresets.BesidePicture)!, width, height, 62, 0, 62, 21);
        var button = OverGamePlaces.MenuButtonAbovePicture(width, 62, 0, 62);

        Assert.All(places.All, place => Assert.False(
            button.Overlaps(new PadRect(
                place.X - (place.Width / 2), place.Y - (place.Height / 2), place.Width, place.Height)),
            $"{button} overlaps {place}"));
        for (var x = 0.0; x <= button.Width; x += 2)
        {
            for (var y = 0.0; y <= button.Height; y += 2)
            {
                Assert.Equal(-1, places.At(button.Left + x, button.Top + y));
            }
        }
    }

    // The picture can be changed alone, and the sides can be swapped. Then the controls are not those that leave the
    // usual place free, and the button goes to another one.
    [Theory]
    [InlineData(874, 402)]
    [InlineData(956, 440)]
    public void NoTouchOnTheButtonMeansAControlOfAShippedPresetHoweverItIsTurned(double width, double height)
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
                    var place = OverGamePlaces.PlaceOfTheMenuButton(isAbovePicture, places, width, 62, 0, 62);
                    var button = OverGamePlaces.MenuButtonAt(place, width, 62, 0, 62);

                    for (var x = 0.0; x <= button.Width; x += 2)
                    {
                        for (var y = 0.0; y <= button.Height; y += 2)
                        {
                            Assert.True(
                                places.At(button.Left + x, button.Top + y) < 0,
                                $"{name}{sides}, above the picture {isAbovePicture}: {button} at {x}/{y}");
                        }
                    }

                    if (place != (isAbovePicture ? MenuButtonPlace.Middle : MenuButtonPlace.Right))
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

    [Theory]
    [MemberData(nameof(Screens))]
    public void TheButtonAtTheLeftKeepsFromItsEdgeWhatTheUsualOneKeepsFromTheRight(
        double width, double height, double left, double top, double right, double bottom)
    {
        var safe = new PadRect(left, top, width - left - right, height - top - bottom);

        var button = OverGamePlaces.MenuButtonAt(MenuButtonPlace.Left, width, left, top, right);

        Assert.True(safe.Encloses(button), $"The menu button {button} is not in {safe}");
        var usual = OverGamePlaces.MenuButton(width, top, left);
        Assert.Equal(
            (width - usual.Right, usual.Top, usual.Width, usual.Height),
            (button.Left, button.Top, button.Width, button.Height));
    }

    // Controls of the player's own, 54 by 44: one so far from the right edge of the safe area, one so far beside its
    // middle, and one so far from the left edge. At 32 and at 0 they lie under the whole button, at 72 and at 40 under a
    // part of it.
    [Theory]
    [InlineData(32, null, null, false, MenuButtonPlace.Middle)]
    [InlineData(32, null, null, true, MenuButtonPlace.Middle)]
    [InlineData(null, 0, null, false, MenuButtonPlace.Right)]
    [InlineData(null, 0, null, true, MenuButtonPlace.Right)]
    [InlineData(32, 40, null, false, MenuButtonPlace.Left)]
    [InlineData(32, 40, null, true, MenuButtonPlace.Left)]
    [InlineData(32, 40, 32, false, MenuButtonPlace.Middle)]
    [InlineData(32, 40, 32, true, MenuButtonPlace.Middle)]
    [InlineData(72, 0, 32, false, MenuButtonPlace.Right)]
    [InlineData(72, 0, 32, true, MenuButtonPlace.Right)]
    [InlineData(32, 0, 32, false, MenuButtonPlace.Right)]
    [InlineData(32, 0, 32, true, MenuButtonPlace.Middle)]
    [InlineData(200, 200, 200, false, MenuButtonPlace.Right)]
    [InlineData(200, 200, 200, true, MenuButtonPlace.Middle)]
    public void TheButtonStandsWhereItCoversLeastOfTheControls(
        int? atTheRight, int? inTheMiddle, int? atTheLeft, bool isAbovePicture, MenuButtonPlace expected)
    {
        var places = new ControlPlaces(
            TestPresets.With(
            [
                .. at(ControlAnchor.TopRight, atTheRight),
                .. at(ControlAnchor.TopMiddle, inTheMiddle),
                .. at(ControlAnchor.TopLeft, atTheLeft),
            ]),
            874, 402, 62, 0, 62, 21);

        Assert.Equal(expected, OverGamePlaces.PlaceOfTheMenuButton(isAbovePicture, places, 874, 62, 0, 62));

        static PresetControl[] at(ControlAnchor anchor, int? across) =>
            across is { } x ? [new(ControlFace.Blank, anchor, x, 30, ControlAction.None)] : [];
    }

    [Theory]
    [InlineData(0, 48)]
    [InlineData(40, 48)]
    [InlineData(62, 70)]
    public void TheButtonKeepsFromTheRightEdge(double safeRight, double right)
    {
        Assert.Equal(right, OverGamePlaces.RightOf(safeRight));
        Assert.Equal(new PadRect(800 - right - 48, 28, 48, 44), OverGamePlaces.MenuButton(800, 20, safeRight));
    }

    // A panel 344 wide on a phone 874 wide: its middle can go from 242 to 632, and 437 is the middle of the screen.
    [Theory]
    [InlineData(437, 0, 0, 437)]
    [InlineData(242, 0, 0, 242)]
    [InlineData(1000, 0, 0, 632)]
    [InlineData(437, 100, 150, 437)]
    [InlineData(437, 421, 453, 242)]
    [InlineData(437, 300, 420, 632)]
    [InlineData(242, 200, 250, 437)]
    [InlineData(242, 250, 300, 632)]
    [InlineData(632, 600, 640, 242)]
    public void ThePanelLeavesTheChosenControlInSightAndMovesOnlyForThat(
        double now, double left, double right, double middle) =>
        Assert.Equal(middle, OverGamePlaces.MiddleOfThePanel(62, 812, 344, now, left, right));

    [Fact]
    public void APanelWithoutRoomToMoveStandsInTheMiddle()
    {
        Assert.Equal(150, OverGamePlaces.MiddleOfThePanel(0, 300, 344, 20, 0, 0));

        // Every place covers all of it, so it stays.
        Assert.Equal(200, OverGamePlaces.MiddleOfThePanel(0, 400, 344, 200, 190, 230));
    }

    // On all four target devices (C-0001 section 2), which have two sizes, with the widest text of one line.
    [Theory]
    [InlineData(874, 402)]
    [InlineData(956, 440)]
    public void TheTextsStandOnNoControlOfAShippedPresetAndNotOnTheButtonHoweverItIsTurned(double width, double height)
    {
        var widest = OverGamePlaces.WidestTexts(width, 62, 62);
        SortedSet<string> tops = [];
        foreach (var name in ShippedPresets.Names)
        {
            var editor = new ControlsEditor(ShippedPresets.Find(name)!);
            foreach (var sides in new[] { "", " swapped" })
            {
                var places = new ControlPlaces(editor.Preset, width, height, 62, 0, 62, 21);
                foreach (var isAbovePicture in new[] { false, true })
                {
                    var button = OverGamePlaces.PlaceOfTheMenuButton(isAbovePicture, places, width, 62, 0, 62);
                    var top = OverGamePlaces.TopOfTheTexts(8, button, width, height, 62, 0, 62, places.All);

                    var texts = new PadRect((width - widest) / 2, top, widest, 30);
                    Assert.False(
                        texts.Overlaps(OverGamePlaces.MenuButtonAt(button, width, 62, 0, 62)), $"{name}{sides}: {top}");
                    Assert.DoesNotContain(places.All, place => texts.Overlaps(new PadRect(
                        place.X - (place.Width / 2), place.Y - (place.Height / 2), place.Width, place.Height)));
                    tops.Add($"{button} {(top == 8 ? "at the edge" : top == 60 ? "below the button" : "below the keys")}");
                }

                editor.Mirror();
            }
        }

        Assert.Equal(
            ["Left below the keys", "Middle below the button", "Right at the edge", "Right below the keys"], tops);
    }

    [Fact]
    public void TheTextsStayWhereTheUpperHalfHasNoRoomForThem()
    {
        ControlPlace[] all = [.. Enumerable.Range(0, 5).Select(row => new ControlPlace(437, 25 + (row * 50), 44, 44, false))];

        Assert.Equal(8, topWith(all));
        Assert.Equal(60, topWith(all, MenuButtonPlace.Middle));
        Assert.Equal(105, topWith(all[..2]));
        Assert.Equal(8, topWith([]));

        // A control at the side is in nobody's way, and with an inset at the top everything counts from below it.
        Assert.Equal(8, topWith([new ControlPlace(150, 25, 44, 44, false)]));
        Assert.Equal(35, topWith(all[..1], safeTop: 20));

        static double topWith(
            ControlPlace[] controls, MenuButtonPlace button = MenuButtonPlace.Right, double safeTop = 0) =>
            OverGamePlaces.TopOfTheTexts(8, button, 874, 402, 62, safeTop, 62, controls);
    }

    [Fact]
    public void TheTextsHaveNoWidthWithoutASafeArea() =>
        Assert.Equal(0, OverGamePlaces.WidestTexts(100, 60, 60));

    [Theory]
    [InlineData(874, 402, 62, 0, 62, 21)]
    [InlineData(956, 440, 62, 0, 62, 21)]
    [InlineData(667, 375, 0, 0, 0, 0)]
    public void TheKeyboardStandsInTheSafeAreaAndLeavesRoomOnItsOtherSide(
        double width, double height, double left, double top, double right, double bottom)
    {
        var safe = new PadRect(left, top, width - left - right, height - top - bottom);
        foreach (var page in new[] { KeyboardPage.Main, KeyboardPage.More })
        {
            var low = OverGamePlaces.Keyboard(width, height, left, top, right, bottom, page, isAtTheTop: false);
            var high = OverGamePlaces.Keyboard(width, height, left, top, right, bottom, page, isAtTheTop: true);

            Assert.True(safe.Encloses(low.Whole) && safe.Encloses(high.Whole));
            Assert.Equal((safe.Bottom - 4, safe.Top + 4), (low.Whole.Bottom, high.Whole.Top));
            Assert.True(low.Whole.Top - safe.Top >= 60);
            Assert.True(safe.Bottom - high.Whole.Bottom >= 60);
            Assert.True(low.UnitHeight >= 34);
            Assert.Equal(safe.Left + (safe.Width / 2), low.Whole.Center.X, 6);
            Assert.True(low.Whole.Width <= (16 * 52) + 16);
            Assert.Equal(low.Whole.Top + OverGamePlaces.HeightOfTheKeyboardBar, low.Board.Top);
            Assert.Equal((low.Whole.Left + 8, low.Whole.Bottom - 8), (low.Board.Left, low.Board.Bottom));
            Assert.Equal(low.Board.Width / 16, low.UnitWidth);
            Assert.Equal(KeyboardLayout.RowsOf(page) * low.UnitHeight, low.Board.Height, 6);
            Assert.Equal(high.Whole.Bottom + 8, OverGamePlaces.TopBelowTheKeyboard(high));
        }
    }
}
