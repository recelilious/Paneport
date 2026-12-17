// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Xunit;

namespace Paneport.Core.Tests.Input;

// docs/design/input.md section 8: the standard layout on the two screens that the plan names,
// one with the safe area of the smallest iPhone, and one that is almost square.
public sealed class PadLayoutTests
{
    public static TheoryData<double, double> Screens() => new()
    {
        { 874, 402 },
        { 956, 440 },
        { 791, 375 },
        { 1133, 744 },
    };

    private static PadLayoutFrame Place(double width, double height) =>
        new(PadLayout.Standard, width, height, insetLeft: 62, insetRight: 62, insetBottom: 20);

    [Fact]
    public void TheStandardLayoutHasThe15ControlsOfTheDocument()
    {
        var ids = PadLayout.Standard.Elements.Select(element => element.Id).Order(StringComparer.Ordinal);

        Assert.Equal(
            ["a", "b", "dpad", "l3", "lb", "left-stick", "lt", "menu", "r3", "rb", "right-stick", "rt", "view", "x", "y"],
            ids);
        Assert.Equal("standard", PadLayout.Standard.Name);
    }

    [Fact]
    public void TheControlsHaveTheKindsAndButtonsOfAGamepad()
    {
        var elements = PadLayout.Standard.Elements.ToDictionary(element => element.Id);

        Assert.Equal(PadButtons.A, elements["a"].Buttons);
        Assert.Equal(PadButtons.B, elements["b"].Buttons);
        Assert.Equal(PadButtons.X, elements["x"].Buttons);
        Assert.Equal(PadButtons.Y, elements["y"].Buttons);
        Assert.All(["a", "b", "x", "y"], id => Assert.Equal(PadElementKind.FaceButton, elements[id].Kind));
        Assert.Equal(PadButtons.LeftShoulder, elements["lb"].Buttons);
        Assert.Equal(PadButtons.RightShoulder, elements["rb"].Buttons);
        Assert.Equal(PadButtons.View, elements["view"].Buttons);
        Assert.Equal(PadButtons.Menu, elements["menu"].Buttons);
        Assert.Equal(PadButtons.LeftThumb, elements["l3"].Buttons);
        Assert.Equal(PadButtons.RightThumb, elements["r3"].Buttons);
        Assert.Equal((PadElementKind.Trigger, PadSide.Left), (elements["lt"].Kind, elements["lt"].Side));
        Assert.Equal((PadElementKind.Trigger, PadSide.Right), (elements["rt"].Kind, elements["rt"].Side));
        Assert.Equal((PadElementKind.Stick, PadSide.Left), (elements["left-stick"].Kind, elements["left-stick"].Side));
        Assert.Equal((PadElementKind.Stick, PadSide.Right), (elements["right-stick"].Kind, elements["right-stick"].Side));
        Assert.Equal(PadElementKind.DPad, elements["dpad"].Kind);
        Assert.All(PadLayout.Standard.Elements, element => Assert.False(string.IsNullOrWhiteSpace(element.Label)));
    }

    [Theory]
    [InlineData("standard")]
    [InlineData("Standard")]
    [InlineData("a layout of a newer app")]
    [InlineData("")]
    [InlineData(null)]
    public void AnUnknownNameFallsBackToTheStandardLayout(string? name) =>
        Assert.Same(PadLayout.Standard, PadLayout.Find(name));

    [Theory]
    [InlineData("standard", true)]
    [InlineData("Standard", true)]
    [InlineData("a-layout-of-a-newer-app", false)]
    [InlineData("a layout of a newer app", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TheAppKnowsOnlyTheNamesOfTheLayoutsThatItShips(string? name, bool known) =>
        Assert.Equal(known, PadLayout.Knows(name));

    [Fact]
    public void TheFrameIsAsWideAsTheSafeAreaAndAtTheBottomOfIt()
    {
        var frame = Place(874, 402);

        Assert.Equal(new PadRect(62, 0, 750, 382), frame.Frame);
        Assert.Equal(382, frame.Unit);
    }

    [Fact]
    public void AnAlmostSquareScreenIsLimitedByItsWidth()
    {
        var frame = new PadLayoutFrame(PadLayout.Standard, 980, 800, 0, 50, 0, 30);

        Assert.Equal(500, frame.Unit, 9);
        Assert.Equal(270, frame.Frame.Top, 9);
        Assert.Equal(980, frame.Frame.Width);
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void EveryControlIsFoundAtItsCenter(double width, double height)
    {
        var frame = Place(width, height);

        foreach (var place in frame.Elements)
        {
            Assert.Equal(place.Element, frame.ElementAt(place.Center.X, place.Center.Y));
        }
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void NoTwoDrawnRectanglesOverlapAndAllLieInsideTheFrame(double width, double height)
    {
        var frame = Place(width, height);

        foreach (var place in frame.Elements)
        {
            Assert.True(frame.Frame.Encloses(place.Drawn), place.Element.Id);
        }

        for (var first = 0; first < frame.Elements.Count; first++)
        {
            for (var second = first + 1; second < frame.Elements.Count; second++)
            {
                var one = frame.Elements[first];
                var other = frame.Elements[second];
                Assert.False(one.Drawn.Overlaps(other.Drawn), $"{one.Element.Id} and {other.Element.Id}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void EveryHitAreaIsAtLeast44PointsAndHoldsItsDrawing(double width, double height)
    {
        var frame = Place(width, height);

        foreach (var place in frame.Elements)
        {
            Assert.True(place.Hit.Width >= 44 && place.Hit.Height >= 44, place.Element.Id);
            Assert.True(place.Hit.Encloses(place.Drawn), place.Element.Id);
        }
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void TheStripAboveTheTriggersHoldsNoHitArea(double width, double height)
    {
        var frame = Place(width, height);
        var strip = new PadRect(frame.Frame.Left, frame.Frame.Top, frame.Frame.Width, 40);

        Assert.All(frame.Elements, place => Assert.False(place.Hit.Overlaps(strip), place.Element.Id));
        for (var x = strip.Left; x < strip.Right; x += 7)
        {
            for (var y = strip.Top; y < strip.Bottom; y += 3)
            {
                Assert.Null(frame.ElementAt(x, y));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void ATouchFarFromEveryControlBelongsToTheGame(double width, double height)
    {
        var frame = Place(width, height);

        Assert.Null(frame.ElementAt(width / 2, height / 3));
        Assert.Null(frame.ElementAt(-10, -10));
        Assert.Null(frame.ElementAt(width + 10, height + 10));
    }

    [Fact]
    public void WhereHitAreasOverlapTheNearerCenterWins()
    {
        var frame = Place(874, 402);
        var stick = frame.Of(Find("left-stick"));
        var click = frame.Of(Find("l3"));
        Assert.True(stick.Hit.Overlaps(click.Hit));

        Assert.Equal(Find("l3"), frame.ElementAt(205, 190));
        Assert.Equal(Find("left-stick"), frame.ElementAt(100, 190));
    }

    [Fact]
    public void AKindFiltersTheSearch()
    {
        var frame = Place(874, 402);
        var stick = frame.Of(Find("left-stick"));

        Assert.Equal(Find("left-stick"), frame.ElementAt(stick.Center.X, stick.Center.Y));
        Assert.Null(frame.ElementAt(stick.Center.X, stick.Center.Y, PadElementKind.FaceButton));
    }

    [Fact]
    public void AMinimumSizeRaisesAHitAreaOnASmallScreen()
    {
        var frame = new PadLayoutFrame(PadLayout.Standard, 320, 200);

        Assert.All(frame.Elements, place => Assert.True(place.Hit.Width >= 44 && place.Hit.Height >= 44));
    }

    [Fact]
    public void AControlOfAnotherLayoutHasNoPlace()
    {
        var frame = Place(874, 402);

        Assert.Throws<ArgumentException>(() => frame.Of(new PadElement(
            "other", PadElementKind.Button, PadButtons.A, PadSide.Left, "?", "Other", PadAnchor.Left, 0.5, 0.5, 0.1, 0.1, 0.1, 0.1)));
    }

    private static PadElement Find(string id) => PadLayout.Standard.Elements.Single(element => element.Id == id);
}
