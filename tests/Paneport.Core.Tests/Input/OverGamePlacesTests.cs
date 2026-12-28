// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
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
    [InlineData(0, 48)]
    [InlineData(40, 48)]
    [InlineData(62, 70)]
    public void TheButtonKeepsFromTheRightEdge(double safeRight, double right)
    {
        Assert.Equal(right, OverGamePlaces.RightOf(safeRight));
        Assert.Equal(new PadRect(800 - right - 48, 28, 48, 44), OverGamePlaces.MenuButton(800, 20, safeRight));
    }

    [Fact]
    public void TheTextsHaveNoWidthWithoutASafeArea() =>
        Assert.Equal(0, OverGamePlaces.WidestTexts(100, 60, 60));
}
