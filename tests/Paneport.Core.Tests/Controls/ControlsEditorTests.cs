// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Xunit;

namespace Paneport.Core.Tests.Controls;

// S8.5.15: changing the controls of a preset with fingers and by name, with steps back and forth.
public sealed class ControlsEditorTests
{
    // On a screen of 874 by 402 with 62, 0, 62 and 21: A stands at 162/281 and B at 362/221, both 52 wide.
    private static readonly PresetControl s_a =
        new(ControlFace.A, ControlAnchor.BottomLeft, 100, 100, ControlAction.Pad(PadPart.A));

    private static readonly PresetControl s_b =
        new(ControlFace.B, ControlAnchor.BottomLeft, 300, 160, ControlAction.Pad(PadPart.B));

    [Fact]
    public void AFingerChoosesTheControlUnderItAndWhereNoneIsTheChoiceEnds()
    {
        var editor = Editor(s_a, s_b);
        Assert.Equal((-1, null), (editor.Chosen, editor.Handle));

        Tap(editor, 362, 221);
        Assert.Equal(1, editor.Chosen);
        Assert.Equal((395.0, 254.0), editor.Handle);

        Tap(editor, 600, 100);
        Assert.Equal(-1, editor.Chosen);
        editor.Choose(1);
        editor.Choose(2);
        Assert.Equal(-1, editor.Chosen);
    }

    [Fact]
    public void AFingerThatMovesLessThanFourPointsOnlyChooses()
    {
        var editor = Editor(s_a);

        editor.Began(1, 162, 281);
        editor.Moved(1, 165.9, 281);
        editor.Ended(1);

        Assert.Equal(0, editor.Chosen);
        Assert.False(editor.CanUndo);
        Assert.Equal(s_a, editor.Preset.Controls[0]);
    }

    [Fact]
    public void ADraggedControlFollowsWithTheOffsetItWasTakenAtAsOneStep()
    {
        var editor = Editor(s_a);

        editor.Began(1, 172, 286);
        editor.Moved(1, 200, 270);
        editor.Moved(1, 222, 256);
        editor.Ended(1);

        Assert.Equal((212.0, 251.0), Middle(editor, 0));
        editor.Undo();
        Assert.Equal((162.0, 281.0), Middle(editor, 0));
        Assert.False(editor.CanUndo);
    }

    [Fact]
    public void ADraggedControlStaysOnTheScreen()
    {
        var editor = Editor(s_a);

        Drag(editor, 162, 281, 2000, 2000);

        Assert.Equal((845.0, 373.0), Middle(editor, 0));
    }

    [Fact]
    public void ADragThatEndsWhereItBeganIsNoStep()
    {
        var editor = Editor(s_a);

        editor.Began(1, 162, 281);
        editor.Moved(1, 250, 250);
        editor.Moved(1, 162, 281);
        editor.Ended(1);

        Assert.False(editor.CanUndo);
        Assert.Equal(s_a, editor.Preset.Controls[0]);
    }

    [Theory]
    [InlineData(366, 150, 362, 150, true, false)]
    [InlineData(250, 225, 250, 221, false, true)]
    [InlineData(358, 217, 362, 221, true, true)]
    [InlineData(441, 100, 437, 100, true, false)]
    [InlineData(368, 150, 368, 150, false, false)]
    public void ADraggedMiddleTakesTheLineOfAnotherControlOrTheMiddleOfTheScreenWithinFivePoints(
        double toX, double toY, double x, double y, bool upright, bool level)
    {
        var editor = Editor(s_a, s_b);
        editor.Began(1, 162, 281);

        editor.Moved(1, toX, toY);

        Assert.Equal((x, y), Middle(editor, 0));
        List<ControlGuide> guides = [];
        if (upright)
        {
            guides.Add(new(true, x));
        }

        if (level)
        {
            guides.Add(new(false, y));
        }

        Assert.Equal(guides, editor.Guides);
        editor.Ended(1);
        Assert.Empty(editor.Guides);
    }

    [Theory]
    [InlineData(537, 300, ControlAnchor.BottomMiddle, 100, 81)]
    [InlineData(538, 300, ControlAnchor.BottomRight, 274, 81)]
    [InlineData(336, 168, ControlAnchor.TopLeft, 274, 168)]
    [InlineData(200, 169, ControlAnchor.BottomLeft, 138, 212)]
    public void APlaceCountsFromTheMiddleOrTheNearerSideAndFromTheNearerEdge(
        double toX, double toY, ControlAnchor anchor, int x, int y)
    {
        var editor = Editor(s_a);

        Drag(editor, 162, 281, toX, toY);

        var control = editor.Preset.Controls[0];
        Assert.Equal((anchor, x, y), (control.Anchor, control.X, control.Y));
    }

    [Theory]
    [InlineData(874, 402)]
    [InlineData(956, 440)]
    public void TheWrittenPlaceGivesTheSamePlaceAgain(double width, double height)
    {
        var editor = new ControlsEditor(TestPresets.With(s_a));
        editor.Fit(width, height, 62, 0, 62, 21);
        for (var x = 29.0; x <= width - 29; x += 7.3)
        {
            if (Math.Abs(x - (width / 2)) <= 5)
            {
                continue;
            }

            for (var y = 29.0; y <= height - 29; y += 5.1)
            {
                editor.Take(TestPresets.With(s_a));
                var (fromX, fromY) = Middle(editor, 0);

                // By way of a far place, so that a place near the start is reached as well.
                editor.Began(1, fromX, fromY);
                editor.Moved(1, 600, 100);
                editor.Moved(1, x, y);
                editor.Ended(1);

                var (atX, atY) = Middle(editor, 0);
                Assert.True(Math.Abs(atX - x) <= 0.501 && Math.Abs(atY - y) <= 0.501, $"{x}/{y} came to {atX}/{atY}");
            }
        }
    }

    // The handle of A is 33 points from its middle across and down.
    [Theory]
    [InlineData(66, 33, 200)]
    [InlineData(10, 49.5, 150)]
    [InlineData(23.1, 23.1, 70)]
    [InlineData(1, 1, 50)]
    [InlineData(500, 500, 200)]
    public void TheHandleSizesByTheLargerOfTheWaysFromTheMiddleWhichStays(double across, double down, int size)
    {
        var editor = Editor(s_a);
        editor.Choose(0);
        editor.Began(1, 195, 314);

        editor.Moved(1, 162 + across, 281 + down);
        editor.Ended(1);

        Assert.Equal(size, editor.Preset.Controls[0].Size);
        Assert.Equal((162.0, 281.0), Middle(editor, 0));
        editor.Undo();
        Assert.Equal(100, editor.Preset.Controls[0].Size);
        Assert.False(editor.CanUndo);
    }

    [Fact]
    public void TheHandleGoesBeforeAControlThatLiesThere()
    {
        var editor = Editor(s_a, s_b with { X = 135, Y = 68 });
        editor.Choose(0);

        editor.Began(1, 195, 314);
        editor.Moved(1, 228, 347);

        Assert.Equal(0, editor.Chosen);
        Assert.Equal(200, editor.Preset.Controls[0].Size);
    }

    // View is 36 points across, and 18 at half its size. Its handle is 25 and 16 points from its middle across and
    // down, so that the reach of the handle goes over a part of it or all of it.
    [Theory]
    [InlineData(100, 10, true)]
    [InlineData(100, 13, false)]
    [InlineData(50, 0, true)]
    [InlineData(50, 2, true)]
    [InlineData(50, 7, true)]
    [InlineData(50, 9, false)]
    [InlineData(50, 16, false)]
    public void ASmallControlIsDraggedAtItsMiddleAndSizedAtItsHandle(int size, double from, bool drags)
    {
        var editor = Editor(s_a with { Face = ControlFace.View, Size = size });
        editor.Choose(0);

        Drag(editor, 162 + from, 281 + from, 122 + from, 251 + from);

        Assert.Equal(drags ? (122.0, 251.0) : (162.0, 281.0), Middle(editor, 0));
        Assert.Equal(drags, editor.Preset.Controls[0].Size == size);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TwoFingersSizeByTheirDistanceAndTheOneThatStaysDragsOnFromWhereItIs(long lifted)
    {
        var editor = Editor(s_a);
        editor.Began(1, 162, 281);
        editor.Began(2, 262, 281);

        editor.Moved(2, 312, 281);
        Assert.Equal(150, editor.Preset.Controls[0].Size);

        editor.Ended(lifted);
        Assert.Equal((162.0, 281.0), Middle(editor, 0));
        var (left, x) = lifted == 1 ? (2, 312.0) : (1, 162.0);
        editor.Moved(left, x + 30, 261);
        editor.Ended(left);
        Assert.Equal((192.0, 261.0), Middle(editor, 0));

        // All from the first finger to the last one is one step.
        editor.Undo();
        Assert.Equal(s_a, editor.Preset.Controls[0]);
        Assert.False(editor.CanUndo);
    }

    [Fact]
    public void AThirdFingerDoesNothing()
    {
        var editor = Editor(s_a, s_b);
        editor.Began(1, 162, 281);
        editor.Began(2, 262, 281);

        editor.Began(3, 362, 221);
        editor.Moved(3, 500, 100);

        Assert.Equal(0, editor.Chosen);
        Assert.Equal(100, editor.Preset.Controls[0].Size);
        Assert.Equal(s_b, editor.Preset.Controls[1]);
    }

    [Fact]
    public void ChangesOfTheSameThingInARowAreOneStep()
    {
        var editor = Editor(s_a);
        size(90);
        size(80);
        editor.Change("opacity", preset => preset with { Strength = 50 });
        size(70);

        editor.Undo();
        Assert.Equal((80, 50), (editor.Preset.Size, editor.Preset.Strength));
        editor.Undo();
        editor.Undo();
        Assert.Equal((100, 100), (editor.Preset.Size, editor.Preset.Strength));
        Assert.False(editor.CanUndo);

        void size(int value) => editor.Change("size", preset => preset with { Size = value });
    }

    [Fact]
    public void AChangeThatChangesNothingOrBreaksALimitIsNone()
    {
        var editor = Editor(s_a);
        var events = 0;
        editor.Changed += (_, _) => events++;

        editor.Change("size", preset => preset with { Size = 100, Controls = [.. preset.Controls] });
        editor.Change("size", preset => preset with { Size = 151 });
        editor.ChangeChosen("size", control => control with { Size = 150 });

        Assert.Equal((0, false), (events, editor.CanUndo));
        Assert.Equal(100, editor.Preset.Size);
    }

    [Fact]
    public void EveryCallThatChangesSomethingSaysSoOnce()
    {
        var editor = Editor(s_a, s_b);
        var events = 0;
        editor.Changed += (_, _) => events++;

        once(() => editor.Began(1, 162, 281));
        once(() => editor.Moved(1, 437, 200));
        once(() => editor.Ended(1));
        once(() => editor.Add(ControlFace.B));
        once(editor.Duplicate);
        once(editor.Remove);
        once(editor.Mirror);
        once(editor.Undo);
        once(editor.Redo);
        once(() => editor.Choose(0));
        once(() => editor.Take(editor.Preset));
        once(() => editor.Fit(956, 440, 62, 0, 62, 21));

        events = 0;
        editor.Fit(956, 440, 62, 0, 62, 21);
        editor.LetGo();
        editor.Ended(7);
        Assert.Equal(0, events);

        void once(Action call)
        {
            events = 0;
            call();
            Assert.Equal(1, events);
        }
    }

    // The panel gets out of the way of a control only once no finger is on it.
    [Fact]
    public void AFingerThatOnlyChoseIsSaidToBeGoneToo()
    {
        var editor = Editor(s_a);
        List<bool> touched = [];
        editor.Changed += (_, _) => touched.Add(editor.IsTouched);

        Tap(editor, 162, 281);
        Tap(editor, 162, 281);
        Tap(editor, 600, 100);

        Assert.Equal([true, false, true, false, false], touched);
    }

    [Fact]
    public void UndoAndRedoBringBackThePresetAndTheChoiceAndANewChangeForgetsWhatWasUndone()
    {
        var editor = Editor(s_a, s_b);
        editor.Choose(1);
        editor.Remove();
        Assert.Equal((-1, 1), (editor.Chosen, editor.Preset.Controls.Count));

        editor.Undo();
        Assert.Equal((1, 2), (editor.Chosen, editor.Preset.Controls.Count));
        editor.Redo();
        Assert.Equal((-1, 1), (editor.Chosen, editor.Preset.Controls.Count));

        editor.Undo();
        editor.Mirror();
        Assert.False(editor.CanRedo);
    }

    [Fact]
    public void TheOldestOfMoreThanAHundredStepsGoes()
    {
        var editor = Editor(s_a);
        for (var step = 1; step <= 101; step++)
        {
            editor.Change($"step {step}", preset => preset with { Strength = 100 - (step % 100) - 1 });
        }

        var undone = 0;
        for (; editor.CanUndo; undone++)
        {
            editor.Undo();
        }

        Assert.Equal((100, 98), (undone, editor.Preset.Strength));
    }

    [Fact]
    public void UndoWhileAFingerIsDownEndsItsDrag()
    {
        var editor = Editor(s_a);
        editor.Began(1, 162, 281);
        editor.Moved(1, 300, 200);

        editor.Undo();
        editor.Moved(1, 400, 200);

        Assert.Equal(s_a, editor.Preset.Controls[0]);
        Assert.Empty(editor.Guides);
        Assert.True(editor.CanRedo);
    }

    // At 100 percent circles of 52 points touch at 48.9 between their middles, a stick of 128 and such a circle at
    // 78.2, and LB and such a circle at 60.2 across and 43.2 down.
    [Theory]
    [InlineData(ControlFace.B, 48, 0, true)]
    [InlineData(ControlFace.B, 49, 0, false)]
    [InlineData(ControlFace.B, 36, 36, false)]
    [InlineData(ControlFace.LeftStick, 78, 0, true)]
    [InlineData(ControlFace.LeftStick, 79, 0, false)]
    [InlineData(ControlFace.LeftShoulder, 60, 43, true)]
    [InlineData(ControlFace.LeftShoulder, 61, 0, false)]
    public void TwoControlsLieOnEachOtherWhereWhatIsDrawnOfThemOverlaps(
        ControlFace face, int across, int down, bool crowded)
    {
        var one = s_a with { Anchor = ControlAnchor.TopLeft, X = 200, Y = 100 };
        var editor = Editor(one, new(face, ControlAnchor.TopLeft, 200 + across, 100 + down, default));

        editor.Choose(0);

        Assert.Equal(crowded, editor.IsCrowded);
    }

    [Fact]
    public void NoControlOfAShippedPresetIsCrowded()
    {
        foreach (var name in ShippedPresets.Names)
        {
            var editor = new ControlsEditor(ShippedPresets.Find(name)!);
            editor.Fit(874, 402, 62, 0, 62, 21);
            for (var control = 0; control < editor.Preset.Controls.Count; control++)
            {
                editor.Choose(control);
                Assert.False(editor.IsCrowded, $"{name} {control}");
            }
        }
    }

    [Fact]
    public void AnAddedControlTakesTheFreePlaceNearestTheMiddleAndIsChosen()
    {
        var editor = Editor();

        editor.Add(ControlFace.A);
        Assert.Equal((437.0, 201.0), Middle(editor, 0));
        Assert.Equal((0, ControlAction.Pad(PadPart.A), 100), (
            editor.Chosen, editor.Preset.Controls[0].Action, editor.Preset.Controls[0].Size));

        editor.Add(ControlFace.B);
        Assert.Equal((1, false), (editor.Chosen, editor.IsCrowded));
        var (x, y) = Middle(editor, 1);
        Assert.InRange(Math.Sqrt(Math.Pow(x - 437, 2) + Math.Pow(y - 201, 2)), 48.9, 80);
    }

    [Fact]
    public void OnlyFacesOfTheKindCanBeAddedAndNoMoreThanFortyControls()
    {
        var editor = Editor();
        editor.Add(ControlFace.Key);
        Assert.Empty(editor.Preset.Controls);

        editor.Take(TestPresets.With([.. Enumerable.Repeat(s_a, 40)]));
        editor.Choose(0);
        Assert.False(editor.CanAdd);
        editor.Add(ControlFace.B);
        editor.Duplicate();
        Assert.Equal((40, false), (editor.Preset.Controls.Count, editor.CanUndo));
    }

    [Theory]
    [InlineData(ControlAnchor.BottomLeft, 100, 100, 186, 305)]
    [InlineData(ControlAnchor.BottomRight, -20, 10, 808, 347)]
    public void ACopyStandsBesideAndBelowOrWhereThatLeavesTheScreenOnTheOtherSide(
        ControlAnchor anchor, int x, int y, double copyX, double copyY)
    {
        var editor = Editor(s_a with { Anchor = anchor, X = x, Y = y, Label = "Hit" }, s_b);
        editor.Choose(0);

        editor.Duplicate();

        Assert.Equal((2, "Hit"), (editor.Chosen, editor.Preset.Controls[2].Label));
        Assert.Equal((copyX, copyY), Middle(editor, 2));
    }

    [Fact]
    public void MirroredControlsChangeSidesAndTwiceIsAsBefore()
    {
        PresetControl[] controls =
        [
            s_a,
            s_a with { Anchor = ControlAnchor.BottomRight },
            s_a with { Anchor = ControlAnchor.TopLeft },
            s_a with { Anchor = ControlAnchor.TopRight },
            s_a with { Anchor = ControlAnchor.TopMiddle, X = 30 },
        ];
        var editor = Editor(controls);

        editor.Mirror();
        Assert.Equal(
            [
                (ControlAnchor.BottomRight, 100), (ControlAnchor.BottomLeft, 100), (ControlAnchor.TopRight, 100),
                (ControlAnchor.TopLeft, 100), (ControlAnchor.TopMiddle, -30),
            ],
            editor.Preset.Controls.Select(control => (control.Anchor, control.X)));
        editor.Mirror();
        Assert.Equal(controls, editor.Preset.Controls);
    }

    [Fact]
    public void TheMenuButtonIsChosenLikeAControlAndCanNeitherBeCopiedNorTakenAway()
    {
        var editor = Editor(s_a);
        var before = editor.Preset;

        Tap(editor, 780, 30);
        Assert.Equal((-1, true), (editor.Chosen, editor.IsMenuButtonChosen));
        Assert.Equal(new ControlPlace(780, 30, 38, 38, true), editor.ChosenPlace);
        Assert.Equal((806.0, 56.0), editor.Handle);
        Assert.False(editor.IsCrowded);

        editor.Duplicate();
        editor.Remove();
        editor.ChangeChosen("size", control => control with { Size = 120 });
        Assert.Same(before, editor.Preset);
        Assert.False(editor.CanUndo);

        editor.Choose(0);
        Assert.False(editor.IsMenuButtonChosen);
        editor.ChooseMenuButton();
        Assert.True(editor.IsMenuButtonChosen);
        Tap(editor, 600, 100);
        Assert.Equal((-1, false, null), (editor.Chosen, editor.IsMenuButtonChosen, editor.ChosenPlace));
    }

    [Fact]
    public void ADraggedMenuButtonIsWrittenWhereItStands()
    {
        var editor = Editor(s_a);

        Drag(editor, 780, 30, 700, 200);

        Assert.Equal(new ControlSpot(ControlAnchor.BottomRight, 112, 181), editor.Preset.MenuButton.Spot);
        Assert.Equal((700.0, 200.0), (editor.MenuButton.Center.X, editor.MenuButton.Center.Y));
        editor.Undo();
        Assert.Null(editor.Preset.MenuButton.Spot);
        Assert.Equal((780.0, 30.0), (editor.MenuButton.Center.X, editor.MenuButton.Center.Y));
        Assert.True(editor.IsMenuButtonChosen);
        Assert.False(editor.CanUndo);
    }

    // A stands at 162/281, and 335 is below it with 6 points between them.
    [Fact]
    public void ADraggedMenuButtonStopsBesideTheControls()
    {
        var editor = Editor(s_a);

        editor.Began(1, 780, 30);
        editor.Moved(1, 164, 290);

        Assert.Equal((162.0, 335.0), (editor.MenuButton.Center.X, editor.MenuButton.Center.Y));
        Assert.Equal([new ControlGuide(true, 162)], editor.Guides);
        editor.Ended(1);
        Assert.Equal(new ControlSpot(ControlAnchor.BottomLeft, 100, 46), editor.Preset.MenuButton.Spot);
    }

    [Fact]
    public void TheMenuButtonMakesWayForADraggedControlAndComesBackWhenThatGoes()
    {
        var editor = Editor(s_a);
        Drag(editor, 780, 30, 400, 200);
        var put = editor.Preset.MenuButton;

        editor.Began(1, 162, 281);
        editor.Moved(1, 400, 200);
        Assert.Equal((400.0, 200.0), Middle(editor, 0));
        Assert.False(editor.MenuButton.Overlaps(editor.Places.All[0].Rect));
        Assert.Equal(put, editor.Preset.MenuButton);

        editor.Moved(1, 200, 100);
        Assert.Equal((400.0, 200.0), (editor.MenuButton.Center.X, editor.MenuButton.Center.Y));
    }

    // From its middle to its handle it is 26 points in both directions.
    [Theory]
    [InlineData(39, 150)]
    [InlineData(200, 150)]
    [InlineData(20.8, 80)]
    [InlineData(5, 70)]
    public void TheHandleSizesTheMenuButtonWithinItsLimits(double across, int size)
    {
        var editor = Editor(s_a);
        editor.ChooseMenuButton();

        Drag(editor, 806, 56, 780 + across, 30);

        Assert.Equal(new PresetMenuButton { Size = size }, editor.Preset.MenuButton);
    }

    [Fact]
    public void TwoFingersSizeTheMenuButtonAndDragItOn()
    {
        var editor = Editor(s_a);

        editor.Began(1, 780, 30);
        editor.Began(2, 780, 80);
        editor.Moved(2, 780, 90);
        Assert.Equal(120, editor.Preset.MenuButton.Size);
        editor.Ended(2);
        editor.Moved(1, 700, 130);
        editor.Ended(1);

        Assert.NotNull(editor.Preset.MenuButton.Spot);
        editor.Undo();
        Assert.Equal(new(), editor.Preset.MenuButton);
    }

    [Fact]
    public void AMenuButtonThatWasPutChangesSidesWithTheControls()
    {
        var editor = Editor(s_a);
        editor.Mirror();
        Assert.Null(editor.Preset.MenuButton.Spot);

        editor.Change("button", preset => preset with
        {
            MenuButton = new() { Spot = new(ControlAnchor.TopLeft, 100, 46), Size = 120 },
        });
        editor.Mirror();
        Assert.Equal(new() { Spot = new(ControlAnchor.TopRight, 100, 46), Size = 120 }, editor.Preset.MenuButton);
        editor.Mirror();
        Assert.Equal(new() { Spot = new(ControlAnchor.TopLeft, 100, 46), Size = 120 }, editor.Preset.MenuButton);
    }

    // Beside the controls and at 16:9, the picture goes from 147.7/76.7 to 726.3/402.
    [Fact]
    public void ThePictureBesideTheControlsIsChosenWhereNothingElseIs()
    {
        var editor = Beside(s_a);
        Assert.Equal(new PadRect(443 / 3.0, 230 / 3.0, 1736 / 3.0, 976 / 3.0), editor.Picture);

        Tap(editor, 437, 240);
        Assert.Equal((-1, true), (editor.Chosen, editor.IsPictureChosen));
        Assert.Equal(
            (437, 239.333), (Math.Round(editor.ChosenPlace!.Value.X, 3), Math.Round(editor.ChosenPlace.Value.Y, 3)));

        // The dot is at the corner of the picture, but not so low that a finger there would leave the app.
        Assert.Equal((725.333, 373), (Math.Round(editor.Handle!.Value.X, 3), editor.Handle.Value.Y));
        Assert.Equal((148.667, 77.667), (Math.Round(editor.Outline!.Value.Left, 3), Math.Round(editor.Outline.Value.Top, 3)));

        Tap(editor, 162, 281);
        Assert.Equal((0, false), (editor.Chosen, editor.IsPictureChosen));
        Tap(editor, 100, 60);
        Assert.Equal((-1, false, null), (editor.Chosen, editor.IsPictureChosen, editor.Outline));
        editor.ChoosePicture();
        editor.Duplicate();
        editor.Remove();
        Assert.True(editor.IsPictureChosen);
        Assert.False(editor.CanUndo);
    }

    [Fact]
    public void APictureOverTheWholeScreenIsNothingToChoose()
    {
        var editor = Editor(s_a);

        Tap(editor, 437, 240);
        editor.ChoosePicture();
        editor.SizePicture(40);
        editor.ShapePicture(PictureShape.Square);
        editor.PutPictureBack();

        Assert.Equal((false, null, false), (editor.IsPictureChosen, editor.Picture, editor.CanUndo));
    }

    // 100 points are 300 pixels, and the picture had 443 beside it and 230 above it.
    [Fact]
    public void ADraggedPictureGetsAPlaceOfItsOwnAndKeepsTheShapeOfTheTitle()
    {
        var editor = Beside(s_a);

        Drag(editor, 437, 240, 337, 140);

        Assert.Equal(
            new PresetPicture { IsBesideControls = true, Frame = new(PictureShape.OfTheTitle, 81, 161, 0) },
            editor.Preset.Picture);
        Assert.Equal((143, 0), (Math.Round(editor.Picture!.Value.Left * 3), editor.Picture.Value.Top));
        editor.Undo();
        Assert.Null(editor.Preset.Picture.Frame);
        Assert.True(editor.IsPictureChosen);
        Assert.False(editor.CanUndo);
    }

    [Fact]
    public void ADraggedPictureStopsWhereItsMiddleIsThatOfTheScreen()
    {
        var editor = Beside(s_a);
        Drag(editor, 437, 240, 337, 140);

        editor.Began(1, 300, 200);
        editor.Moved(1, 396, 240);
        Assert.Equal((500, 500), (editor.Frame.X, editor.Frame.Y));
        Assert.Equal([new(true, 437), new ControlGuide(false, 201)], editor.Guides);
        editor.Moved(1, 300, 200);
        editor.Ended(1);

        Assert.Equal((161, 0), (editor.Frame.X, editor.Frame.Y));
        editor.Undo();
        Assert.False(editor.CanUndo);
    }

    // The middle of the picture is at 437/239.3, and the dot 288.3 to the right of it.
    [Theory]
    [InlineData(1.2, 97)]
    [InlineData(1.5, 100)]
    [InlineData(0.8, 65)]
    public void TheHandleSizesThePictureWithinItsLimits(double further, int size)
    {
        var editor = Beside(s_a);
        editor.ChoosePicture();
        var (x, y) = editor.Handle!.Value;

        Drag(editor, x, y, 437 + ((x - 437) * further), 240 + ((y - 240) * further));

        Assert.Equal(size, editor.Frame.Size);
        Assert.Equal(PictureShape.OfTheTitle, editor.Preset.Picture.Frame!.Shape);
        Assert.True(editor.IsPictureInItsPlace);
    }

    [Fact]
    public void TwoFingersSizeThePicture()
    {
        var editor = Beside(s_a);

        editor.Began(1, 400, 200);
        editor.Began(2, 500, 200);
        editor.Moved(2, 460, 200);
        editor.Ended(2);
        editor.Ended(1);

        Assert.Equal(49, editor.Frame.Size);
        editor.Undo();
        Assert.Null(editor.Preset.Picture.Frame);
    }

    // The title's own shape stays the title's, so that a preset goes with the setting of every title.
    [Fact]
    public void AShapeIsAStepOfItsOwnAndTheTitlesIsLeftToTheTitle()
    {
        var editor = Beside(s_a);
        Assert.Equal(PictureShape.Ratio16x9, editor.ShapeOfThePicture);
        editor.ShapePicture(PictureShape.Ratio16x9);
        Assert.False(editor.CanUndo);

        editor.ShapePicture(PictureShape.Ratio3x4);
        editor.ShapePicture(PictureShape.Ratio4x3);
        Assert.Equal(new(PictureShape.Ratio4x3, 81, 500, 1000), editor.Preset.Picture.Frame);
        editor.ShapePicture(PictureShape.Ratio16x9);
        Assert.Equal(new(PictureShape.OfTheTitle, 81, 500, 1000), editor.Preset.Picture.Frame);

        editor.Undo();
        editor.Undo();
        Assert.Equal(PictureShape.Ratio3x4, editor.ShapeOfThePicture);
        editor.Undo();
        Assert.Null(editor.Preset.Picture.Frame);
    }

    // 16:10 is a shape of titles alone, so it is a choice of its own there, and leaves the shape to the title again.
    [Fact]
    public void AShapeThatNoPresetCanNameIsChosenAsTheTitles()
    {
        var editor = Beside(s_a);
        Assert.False(editor.IsTitleShapeUnnamed);
        editor.TakeGame(AspectRatio.Ratio16x10, new());
        Assert.Equal((PictureShape.OfTheTitle, true), (editor.ShapeOfThePicture, editor.IsTitleShapeUnnamed));

        editor.ShapePicture(PictureShape.Ratio16x9);
        Assert.Equal((PictureShape.Ratio16x9, PictureShape.Ratio16x9), (editor.ShapeOfThePicture, editor.Frame.Shape));
        editor.ShapePicture(PictureShape.OfTheTitle);

        Assert.Equal((PictureShape.OfTheTitle, PictureShape.OfTheTitle), (editor.ShapeOfThePicture, editor.Frame.Shape));
        Assert.Equal(
            [AspectRatio.Ratio16x10],
            Enum.GetValues<AspectRatio>().Where(shape => PictureFrames.ShapeOf(shape) is null));
    }

    // A preset without a frame goes with the shape of every title, and an app from before can read it.
    [Fact]
    public void ASizeThatComesBackLeavesThePresetAsItWas()
    {
        var editor = Beside(s_a);
        var before = ControlPresetCode.Write(editor.Preset);

        editor.SizePicture(82);
        editor.SizePicture(90);
        Assert.StartsWith("PP2-", ControlPresetCode.Write(editor.Preset), StringComparison.Ordinal);
        editor.SizePicture(81);
        Assert.Equal((before, false), (ControlPresetCode.Write(editor.Preset), editor.CanUndo));

        editor.Began(1, 400, 200);
        editor.Began(2, 500, 200);
        editor.Moved(2, 460, 200);
        Assert.Equal(49, editor.Frame.Size);
        editor.Moved(2, 500, 200);
        editor.Ended(2);
        editor.Ended(1);
        Assert.Equal((before, false), (ControlPresetCode.Write(editor.Preset), editor.CanUndo));

        editor.ChoosePicture();
        var (x, y) = editor.Handle!.Value;
        editor.Began(1, x, y);
        editor.Moved(1, x - 60, y - 60);
        Assert.NotEqual(81, editor.Frame.Size);
        editor.Moved(1, x, y);
        editor.Ended(1);
        Assert.Equal((before, false), (ControlPresetCode.Write(editor.Preset), editor.CanUndo));

        // What the player had made of the size with an app from before stays that too.
        editor.Take(editor.Preset with { Picture = new() { IsBesideControls = true, Size = 80 } });
        editor.SizePicture(70);
        editor.SizePicture(65);
        Assert.Equal((new() { IsBesideControls = true, Size = 80 }, false), (editor.Preset.Picture, editor.CanUndo));
    }

    // A title that is to fill the screen is drawn at 16:9 beside the controls, and at the screen's shape again from the
    // first start without them.
    [Fact]
    public void TheNextStartOverTheWholeScreenHasTheTitlesOwnShape()
    {
        var beside = new PresetPicture { IsBesideControls = true };
        var editor = new ControlsEditor(TestPresets.With(s_a) with { Picture = beside });
        editor.TakeGame(AspectRatio.Screen, beside);
        editor.Fit(874, 402, 62, 0, 62, 21);
        Assert.Equal(editor.Monitors.Now, editor.Monitors.Next);
        Assert.Equal((1736, 976), (editor.Monitors.Now.Width, editor.Monitors.Now.Height));

        editor.Change("way", preset => preset with { Picture = new() });

        Assert.Equal((1736, 976), (editor.Monitors.Now.Width, editor.Monitors.Now.Height));
        Assert.Equal((2622, 1206), (editor.Monitors.Next.Width, editor.Monitors.Next.Height));
    }

    [Fact]
    public void APictureThatWasMovedGoesBackToTheMiddleWithItsShapeAndItsSize()
    {
        var editor = Beside(s_a);
        editor.ShapePicture(PictureShape.Square);
        editor.SizePicture(60);
        editor.SizePicture(50);
        Assert.True(editor.IsPictureInItsPlace);
        Drag(editor, 437, 300, 200, 100);
        Assert.False(editor.IsPictureInItsPlace);

        editor.PutPictureBack();

        Assert.True(editor.IsPictureInItsPlace);
        Assert.Equal((PictureShape.Square, 50, 500), (editor.Frame.Shape, editor.Frame.Size, editor.Frame.X));
        for (var step = 0; step < 4; step++)
        {
            Assert.True(editor.CanUndo);
            editor.Undo();
        }

        Assert.False(editor.CanUndo);
    }

    // A game that began over the whole screen goes on in the shape of the screen, inside of the room.
    [Fact]
    public void TheRoomOfThePictureIsThatOfThePresetWhateverTheGameBeganWith()
    {
        var editor = Beside(s_a);
        editor.TakeGame(AspectRatio.Screen, new());
        Assert.Equal((437, 316), (Math.Round(editor.Picture!.Value.Left * 3), Math.Round(editor.Picture.Value.Top * 3)));

        editor.SizePicture(80);

        Assert.Equal(new(PictureShape.OfTheTitle, 80, 500, 975), editor.Preset.Picture.Frame);
        Assert.Equal((454, 236), (Math.Round(editor.Picture!.Value.Left * 3), Math.Round(editor.Picture.Value.Top * 3)));
        Assert.Equal((1714, 964), (Math.Round(editor.Picture.Value.Width * 3), Math.Round(editor.Picture.Value.Height * 3)));
    }

    [Fact]
    public void AFullPictureEndsTheChoiceAndUndoBringsItBack()
    {
        var editor = Beside(s_a);
        editor.ChoosePicture();

        editor.Change("way", preset => preset with { Picture = preset.Picture with { IsBesideControls = false } });
        Assert.Equal((false, null), (editor.IsPictureChosen, editor.Picture));
        editor.Undo();

        Assert.True(editor.IsPictureChosen);
    }

    [Fact]
    public void TakingAPresetBeginsAnew()
    {
        var editor = Editor(s_a);
        editor.Began(1, 162, 281);
        editor.Moved(1, 300, 200);

        editor.Take(TestPresets.With(s_b));
        editor.Moved(1, 400, 200);

        Assert.Equal((-1, false, false), (editor.Chosen, editor.CanUndo, editor.CanRedo));
        Assert.Equal([s_b], editor.Preset.Controls);
        Assert.Empty(editor.Guides);
    }

    [Fact]
    public void WhateverFingersAndChangesDoThePresetKeepsTheLimitsAndAllCanBeUndone()
    {
        for (var seed = 0; seed < 200; seed++)
        {
            var random = new Random(seed);
            var begun = ShippedPresets.Find(ShippedPresets.Names[seed % ShippedPresets.Names.Count])!;
            var editor = new ControlsEditor(begun);
            editor.Fit(874, 402, 62, 0, 62, 21);
            var safe = new PadRect(62, 0, 750, 381);
            var steps = 0;
            for (var call = 0; call < 60; call++)
            {
                var (finger, x, y) = (random.Next(3), (random.NextDouble() * 1000) - 60, (random.NextDouble() * 520) - 60);
                if (random.Next(2) == 0 && editor.Preset.Controls.Count > 0)
                {
                    var place = editor.Places.All[random.Next(editor.Places.All.Count)];
                    (x, y) = (place.X, place.Y);
                }

                switch (random.Next(20))
                {
                    case 0 or 1:
                        editor.Began(finger, x, y);
                        break;
                    case 2 or 3:
                        editor.Moved(finger, x, y);
                        break;
                    case 4:
                        editor.Ended(finger);
                        break;
                    case 5:
                        editor.Add((ControlFace)random.Next(20));
                        break;
                    case 6:
                        editor.Duplicate();
                        break;
                    case 7 when steps++ % 3 == 0:
                        editor.Remove();
                        break;
                    case 8:
                        editor.Mirror();
                        break;
                    case 9:
                        editor.Undo();
                        break;
                    case 10:
                        editor.Redo();
                        break;
                    case 11:
                        editor.Choose(random.Next(-2, 20));
                        break;
                    case 12:
                        editor.ChangeChosen("own", control => control with { Size = random.Next(40, 220) });
                        break;
                    case 13:
                        editor.Began(finger, editor.MenuButton.Center.X, editor.MenuButton.Center.Y);
                        break;
                    case 14:
                        editor.Change("way", preset => preset with
                        {
                            Picture = preset.Picture with { IsBesideControls = !preset.Picture.IsBesideControls },
                        });
                        break;
                    case 15:
                        editor.ChoosePicture();
                        break;
                    case 16:
                        editor.SizePicture(random.Next(0, 130));
                        break;
                    case 17:
                        editor.ShapePicture((PictureShape)random.Next(1, 8));
                        break;
                    case 18:
                        editor.PutPictureBack();
                        break;
                    default:
                        editor.Change("size", preset => preset with { Size = random.Next(40, 160) });
                        break;
                }

                Assert.Null(ControlPresetRules.BrokenBy(editor.Preset));
                Assert.True(safe.Encloses(editor.MenuButton), $"seed {seed}: {editor.MenuButton}");
                Assert.Equal(editor.Preset.Picture.IsBesideControls, editor.Picture is not null);
                Assert.True(editor.Picture is not null || !editor.IsPictureChosen);
            }

            editor.LetGo();
            while (editor.CanUndo)
            {
                editor.Undo();
            }

            Assert.True(ControlsEditor.Same(begun, editor.Preset), $"seed {seed}");
        }
    }

    private static ControlsEditor Editor(params PresetControl[] controls)
    {
        var editor = new ControlsEditor(TestPresets.With(controls));
        editor.Fit(874, 402, 62, 0, 62, 21);
        return editor;
    }

    // The same with the picture beside the controls, of a game that began like that.
    private static ControlsEditor Beside(params PresetControl[] controls)
    {
        var picture = new PresetPicture { IsBesideControls = true };
        var editor = new ControlsEditor(TestPresets.With(controls) with { Picture = picture });
        editor.TakeGame(AspectRatio.Ratio16x9, picture);
        editor.Fit(874, 402, 62, 0, 62, 21);
        return editor;
    }

    private static (double X, double Y) Middle(ControlsEditor editor, int control) =>
        (editor.Places.All[control].X, editor.Places.All[control].Y);

    private static void Tap(ControlsEditor editor, double x, double y)
    {
        editor.Began(1, x, y);
        editor.Ended(1);
    }

    private static void Drag(ControlsEditor editor, double x, double y, double toX, double toY)
    {
        editor.Began(1, x, y);
        editor.Moved(1, toX, toY);
        editor.Ended(1);
    }
}
