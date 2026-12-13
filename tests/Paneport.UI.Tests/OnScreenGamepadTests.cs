// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Paneport.Core.Input;
using Paneport.UI.Input;
using Xunit;

namespace Paneport.UI.Tests;

// S6.1.5: the on-screen gamepad on its own, in a window with no background, as it lies over the
// game view: what its controls make of touches, and what it hits and what it lets through.
public sealed class OnScreenGamepadTests
{
    [AvaloniaFact]
    public void ATapOnAPressesAAndTheLiftReleasesIt()
    {
        using var pad = new PadWindow();

        var finger = pad.Down(pad.Center("a"));
        Assert.Equal(new PadState(PadButtons.A), pad.Gamepad.State);
        Assert.Equal(1, pad.Reports);

        pad.Up(finger, pad.Center("a"));
        Assert.Equal(PadState.Neutral, pad.Gamepad.State);
        Assert.Equal(2, pad.Reports);
    }

    [AvaloniaFact]
    public void EachControlHasANameInWordsForAScreenReader()
    {
        using var pad = new PadWindow();

        var peers = pad.Gamepad.GetVisualChildren().OfType<Control>().Select(ControlAutomationPeer.CreatePeerForElement).ToList();

        Assert.All(peers, peer => Assert.True(peer.IsControlElement()));
        var names = peers.Select(peer => peer.GetName()).ToList();
        Assert.Equal(PadLayout.Standard.Elements.Select(element => element.Name).Order(), names.Order());
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.Contains("Left stick", names);

        // The overlay's own button is called Menu.
        Assert.DoesNotContain("Menu", names);
    }

    [AvaloniaFact]
    public void AMouseClickWorksLikeATouch()
    {
        using var pad = new PadWindow();

        pad.Window.MouseDown(pad.Center("x"), Avalonia.Input.MouseButton.Left);
        Assert.Equal(new PadState(PadButtons.X), pad.Gamepad.State);
        pad.Window.MouseUp(pad.Center("x"), Avalonia.Input.MouseButton.Left);

        Assert.Equal(PadState.Neutral, pad.Gamepad.State);
    }

    [AvaloniaFact]
    public void ADragOnTheLeftStickMovesItsAxesAndEachMoveIsOneReport()
    {
        using var pad = new PadWindow();
        var center = pad.Center("left-stick");
        var radius = pad.Drawn("left-stick").Width / 2;

        var finger = pad.Down(center);
        Assert.Equal(PadState.Neutral, pad.Gamepad.State);
        Assert.Equal(0, pad.Reports);

        // Up and to the right, as far as the ring: the deflection is limited to the circle.
        pad.Move(finger, new Point(center.X + (radius * 0.6), center.Y - (radius * 0.6)));
        var state = pad.Gamepad.State;
        Assert.True(state.LeftX > 16000, $"X {state.LeftX}");
        Assert.True(state.LeftY > 16000, $"{state.LeftY}");
        Assert.Equal(0, state.RightX);
        Assert.Equal(1, pad.Reports);

        pad.Move(finger, new Point(center.X + (radius * 5), center.Y));
        Assert.Equal(short.MaxValue, pad.Gamepad.State.LeftX);
        Assert.Equal(0, pad.Gamepad.State.LeftY);

        pad.Up(finger, center);
        Assert.Equal(PadState.Neutral, pad.Gamepad.State);
    }

    [AvaloniaFact]
    public void TwoFingersOnTwoControlsPressBoth()
    {
        using var pad = new PadWindow();

        var first = pad.Down(pad.Center("a"));
        var second = pad.Down(pad.Center("lt"));

        Assert.Equal(new PadState(PadButtons.A, LeftTrigger: 255), pad.Gamepad.State);

        pad.Up(first, pad.Center("a"));
        Assert.Equal(new PadState(PadButtons.None, LeftTrigger: 255), pad.Gamepad.State);
        pad.Up(second, pad.Center("lt"));
        Assert.Equal(PadState.Neutral, pad.Gamepad.State);
    }

    [AvaloniaFact]
    public void AFingerSlidesBetweenFaceButtonsButNotOffAStick()
    {
        using var pad = new PadWindow();

        var finger = pad.Down(pad.Center("a"));
        pad.Move(finger, pad.Center("b"));
        Assert.Equal(new PadState(PadButtons.B), pad.Gamepad.State);
        pad.Move(finger, pad.Center("x"));
        Assert.Equal(new PadState(PadButtons.X), pad.Gamepad.State);
        pad.Up(finger, pad.Center("x"));

        // A button that is no face button stays pressed wherever the finger goes.
        var shoulder = pad.Down(pad.Center("lb"));
        pad.Move(shoulder, pad.Center("a"));
        Assert.Equal(new PadState(PadButtons.LeftShoulder), pad.Gamepad.State);
        pad.Up(shoulder, pad.Center("a"));
        Assert.Equal(PadState.Neutral, pad.Gamepad.State);
    }

    [AvaloniaFact]
    public void TheDPadShowsAndSendsItsDirection()
    {
        using var pad = new PadWindow();
        var center = pad.Center("dpad");
        var reach = pad.Drawn("dpad").Width / 2;

        var finger = pad.Down(new Point(center.X - (reach * 0.8), center.Y));

        Assert.Equal(new PadState(PadButtons.DPadLeft), pad.Gamepad.State);
        pad.Up(finger, center);
    }

    [AvaloniaFact]
    public void ALostCaptureCountsAsLifted()
    {
        using var pad = new PadWindow();
        IPointer? pointer = null;
        pad.Window.AddHandler(
            InputElement.PointerPressedEvent,
            (_, e) => pointer = e.Pointer,
            RoutingStrategies.Bubble,
            handledEventsToo: true);

        pad.Down(pad.Center("a"));
        Assert.Equal(new PadState(PadButtons.A), pad.Gamepad.State);
        Assert.NotNull(pointer);

        // Something else takes the pointer, or the system takes it away.
        pointer.Capture(null);

        Assert.Equal(PadState.Neutral, pad.Gamepad.State);
        Assert.Equal(2, pad.Reports);
    }

    [AvaloniaFact]
    public void ATouchOutsideEveryControlIsNotHitAndAnInsideOneIsHitWhereNothingIsDrawn()
    {
        using var pad = new PadWindow();
        var frame = pad.Gamepad.Frame;

        // The middle of the strip above the triggers, and the middle of the bottom edge, between
        // the d-pad and the right stick, are in no hit area.
        var free = new[] { new Point(437, 20), new Point(437, 300), new Point(150, 20), new Point(720, 380) };
        foreach (var point in free)
        {
            Assert.Null(frame.ElementAt(point.X, point.Y));
            Assert.False(TouchPassThroughKeeps(pad, point), $"{point}");
        }

        var passed = pad.Down(free[0]);
        Assert.Equal(PadState.Neutral, pad.Gamepad.State);
        Assert.Equal(0, pad.Reports);
        pad.Up(passed, free[0]);

        // Just inside A's hit area but outside the circle that is drawn.
        var a = pad.Center("a");
        var beside = new Point(a.X + (pad.Drawn("a").Width / 2) + 2, a.Y);
        Assert.False(pad.DrawnContains("a", beside));
        Assert.True(frame.Of(Element("a")).Hit.Contains(beside.X, beside.Y));
        Assert.True(TouchPassThroughKeeps(pad, beside));
        var pressed = pad.Down(beside);
        Assert.Equal(new PadState(PadButtons.A), pad.Gamepad.State);
        pad.Up(pressed, beside);

        // The same for the middle of every control and for one point outside each hit area.
        foreach (var place in frame.Elements)
        {
            var middle = new Point(place.Center.X, place.Center.Y);
            Assert.True(TouchPassThroughKeeps(pad, middle), place.Element.Id);
            var outside = new Point(place.Hit.Right + 3, place.Hit.Top - 3);
            if (frame.ElementAt(outside.X, outside.Y) is null)
            {
                Assert.False(TouchPassThroughKeeps(pad, outside), place.Element.Id);
            }
        }
    }

    [AvaloniaFact]
    public void ASuspendedGamepadLetsGoAndTakesNothingUntilItIsBack()
    {
        using var pad = new PadWindow();
        pad.Down(pad.Center("a"));
        var stick = pad.Down(pad.Center("left-stick"));
        pad.Move(stick, new Point(pad.Center("left-stick").X + 40, pad.Center("left-stick").Y));
        Assert.NotEqual(PadState.Neutral, pad.Gamepad.State);

        pad.Gamepad.IsSuspended = true;
        Assert.Equal(PadState.Neutral, pad.Gamepad.State);
        var reports = pad.Reports;

        pad.Down(pad.Center("b"));
        Assert.Equal(PadState.Neutral, pad.Gamepad.State);
        Assert.Equal(reports, pad.Reports);

        pad.Gamepad.IsSuspended = false;
        pad.Down(pad.Center("y"));
        Assert.Equal(new PadState(PadButtons.Y), pad.Gamepad.State);
    }

    [AvaloniaFact]
    public void AGamepadThatHidesOrLeavesTheTreeLetsGo()
    {
        using var pad = new PadWindow();
        pad.Down(pad.Center("a"));
        pad.Gamepad.IsVisible = false;
        Assert.Equal(PadState.Neutral, pad.Gamepad.State);

        pad.Gamepad.IsVisible = true;
        pad.Settle();
        pad.Down(pad.Center("b"));
        Assert.Equal(new PadState(PadButtons.B), pad.Gamepad.State);
        pad.Window.Content = null;
        Assert.Equal(PadState.Neutral, pad.Gamepad.State);
    }

    [AvaloniaFact]
    public void ASafeAreaMovesTheControlsAndLaysThemOutAgain()
    {
        using var pad = new PadWindow(safeArea: new Thickness(0));
        var before = pad.Center("left-stick");
        var unit = pad.Gamepad.Frame.Unit;
        var held = pad.Down(pad.Center("a"));
        Assert.Equal(new PadState(PadButtons.A), pad.Gamepad.State);

        pad.Gamepad.SafeArea = new Thickness(62, 0, 62, 21);
        pad.Settle();

        // A change of the layout lets go of the fingers that were down.
        Assert.Equal(PadState.Neutral, pad.Gamepad.State);
        var after = pad.Center("left-stick");
        Assert.True(after.X > before.X + 5, $"{before.X} to {after.X}");
        Assert.Equal(402 - 21, pad.Gamepad.Frame.Frame.Bottom, 3);
        Assert.Equal(62, pad.Gamepad.Frame.Frame.Left, 3);
        Assert.True(pad.Gamepad.Frame.Unit <= unit);

        // The controls that Avalonia lays out lie on the frame's places.
        foreach (var (place, child) in pad.Gamepad.Frame.Elements.Zip(pad.Gamepad.Children))
        {
            Assert.Equal(place.Hit.Left, child.Bounds.Left, 0.6);
            Assert.Equal(place.Hit.Top, child.Bounds.Top, 0.6);
        }

        pad.Up(held, after);
    }

    [AvaloniaFact]
    public void TheColoredPaletteColorsTheFourLettersAndThePlainOneDoesNot()
    {
        Assert.Same(PadPalette.Plain, new OnScreenGamepad().Palette);
        Assert.Same(PadPalette.Plain.Glyph, PadPalette.Plain.LetterOf(PadButtons.A));
        Assert.Same(PadPalette.Plain.PressedFill, PadPalette.Plain.PressedFillOf(PadButtons.Y));

        var letters = new[] { PadButtons.A, PadButtons.B, PadButtons.X, PadButtons.Y }
            .Select(PadPalette.Colored.LetterOf)
            .ToList();
        Assert.Equal(4, letters.Distinct().Count());
        Assert.DoesNotContain(PadPalette.Colored.Glyph, letters);
        Assert.Same(PadPalette.Colored.Glyph, PadPalette.Colored.LetterOf(PadButtons.LeftShoulder));
    }

    internal static PadElement Element(string id) => PadLayout.Standard.Elements.Single(element => element.Id == id);

    private static bool TouchPassThroughKeeps(PadWindow pad, Point point) => Paneport.UI.Input.TouchPassThrough.Keeps(pad.Window, point);

    // The gamepad alone in a window with no background, at the size of an iPhone 16 Pro held sideways.
    private sealed class PadWindow : IDisposable
    {
        public PadWindow(Thickness? safeArea = null)
        {
            Gamepad = new OnScreenGamepad { SafeArea = safeArea ?? new Thickness(62, 0, 62, 21) };
            Gamepad.StateChanged += (_, _) => Reports++;
            Window = new Window { Width = 874, Height = 402, Background = null, Content = Gamepad };
            Window.Show();
            Settle();
            Reports = 0;
        }

        public OnScreenGamepad Gamepad { get; }

        public Window Window { get; }

        public int Reports { get; private set; }

        public Point Center(string id)
        {
            var center = Gamepad.Frame.Of(Element(id)).Center;
            return new Point(center.X, center.Y);
        }

        public PadRect Drawn(string id) => Gamepad.Frame.Of(Element(id)).Drawn;

        // Whether the circle or the rectangle of a control that is drawn holds a point.
        public bool DrawnContains(string id, Point point)
        {
            var drawn = Drawn(id);
            var center = Center(id);
            var dx = (point.X - center.X) / (drawn.Width / 2);
            var dy = (point.Y - center.Y) / (drawn.Height / 2);
            return (dx * dx) + (dy * dy) <= 1;
        }

        public IHeadlessTouchPointer Down(Point point)
        {
            var finger = Window.TouchBegin(point);
            Settle();
            return finger;
        }

        public void Move(IHeadlessTouchPointer finger, Point point)
        {
            Window.TouchMove(finger, point);
            Settle();
        }

        public void Up(IHeadlessTouchPointer finger, Point point)
        {
            Window.TouchEnd(finger, point);
            Settle();
        }

        // Hit testing reads the compositor's tree, which follows the visual tree after a render tick.
        public void Settle()
        {
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose() => Window.Close();
    }
}
