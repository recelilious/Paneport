// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Tests.Controls;
using Xunit;

namespace Paneport.Core.Tests.Input;

/// <summary>The texts, the panel and the keyboard over a game (<c>docs/design/input.md</c> section 8).</summary>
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
        var button = Button(width, height, left, top, right, bottom);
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
        Assert.InRange(end, Button(width, height, left, top, right, bottom).Right, width);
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
                    var button = MenuButtonPlaces.Of(places, areShown: true, isAbovePicture);
                    var top = OverGamePlaces.TopOfTheTexts(8, button, width, height, 62, 0, 62, places.All);

                    var texts = new PadRect((width - widest) / 2, top, widest, 30);
                    Assert.False(texts.Overlaps(button), $"{name}{sides}: {top}");
                    Assert.DoesNotContain(places.All, place => texts.Overlaps(place.Rect));
                    var side = button.Center.X == width / 2 ? "Middle" : button.Center.X < width / 2 ? "Left" : "Right";
                    tops.Add($"{side} {(top == 8 ? "at the edge" : top == 58 ? "below the button" : "below the keys")}");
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
        Assert.Equal(60, topWith(all, buttonAt: 413));
        Assert.Equal(105, topWith(all[..2]));
        Assert.Equal(8, topWith([]));

        // A control at the side is in nobody's way, and with an inset at the top everything counts from below it.
        Assert.Equal(8, topWith([new ControlPlace(150, 25, 44, 44, false)]));
        Assert.Equal(35, topWith(all[..1], safeTop: 20));

        // A button that stands lower is in nobody's way, and between two controls it counts as they do.
        Assert.Equal(8, topWith([], buttonAt: 413, buttonTop: 100));
        Assert.Equal(112, topWith(all[..1], buttonAt: 413, buttonTop: 60));

        static double topWith(
            ControlPlace[] controls, double buttonAt = 756, double buttonTop = 8, double safeTop = 0) =>
            OverGamePlaces.TopOfTheTexts(
                8, new(buttonAt, safeTop + buttonTop, 48, 44), 874, 402, 62, safeTop, 62, controls);
    }

    [Fact]
    public void TheTextsHaveNoWidthWithoutASafeArea() =>
        Assert.Equal(0, OverGamePlaces.WidestTexts(100, 60, 60));

    // Where the button stands with nothing in its way.
    private static PadRect Button(
        double width, double height, double left, double top, double right, double bottom) =>
        MenuButtonPlaces.Of(
            new ControlPlaces(TestPresets.With(), width, height, left, top, right, bottom), areShown: true, false);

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
