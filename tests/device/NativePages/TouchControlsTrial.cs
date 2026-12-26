// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using CoreAnimation;
using CoreGraphics;
using GameController;
using Metal;
using MetalKit;
using Paneport.Core.Input;
using TouchController;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// On the test branch alone: Apple's on-screen controls in the places of the present layout (docs/design/input.md
// section 8), over a made-up picture that is bright on the left and dark on the right.
internal sealed class TouchControlsTrial : UIViewController, IMTKViewDelegate
{
    private readonly Action<string> _say;
    private readonly Stopwatch _drawing = new();
    private TCTouchController? _controls;
    private PadLayoutFrame? _places;
    private IMTLCommandQueue? _queue;
    private int _drawn;

    private TouchControlsTrial(Action<string> say)
    {
        _say = say;
        ModalPresentationStyle = UIModalPresentationStyle.FullScreen;
    }

    public static async Task ShowAsync(UIViewController below, Action<string> say)
    {
        var trial = new TouchControlsTrial(say);
        await below.PresentViewControllerAsync(trial, false);
        await Task.Delay(500);
        say($"seen: touch: supported: {TCTouchController.Supported}");
        if (TCTouchController.Supported)
        {
            trial.Build();
            await Task.Delay(1000);
            await trial.PressAsync();
        }
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        var picture = new CAGradientLayer
        {
            Colors = [UIColor.White.CGColor, UIColor.SystemTeal.CGColor, UIColor.Brown.CGColor, UIColor.Black.CGColor],
            StartPoint = new CGPoint(0, 0.4),
            EndPoint = new CGPoint(1, 0.6),
            Frame = new CGRect(0, 0, 1000, 1000),
        };
        View!.Layer.AddSublayer(picture);
    }

    public void DrawableSizeWillChange(MTKView view, CGSize size)
    {
        if (_controls is { } controls)
        {
            controls.Size = view.Bounds.Size;
            controls.DrawableSize = size;
        }
    }

    public void Draw(MTKView view)
    {
        if (_controls is not { } controls || view.CurrentRenderPassDescriptor is not { } pass
            || view.CurrentDrawable is not { } drawable || _queue?.CommandBuffer() is not { } buffer)
        {
            return;
        }

        _drawing.Start();
        var encoder = buffer.CreateRenderCommandEncoder(pass);
        controls.Render(encoder);
        encoder.EndEncoding();
        _drawing.Stop();
        _drawn++;
        buffer.PresentDrawable(drawable);
        buffer.Commit();
    }

    private void Build()
    {
        var bounds = View!.Bounds;
        var safe = View.SafeAreaInsets;
        var device = MTLDevice.SystemDefault!;
        _queue = device.CreateCommandQueue();
        var view = new MTKView(bounds, device)
        {
            Opaque = false,
            BackgroundColor = UIColor.Clear,
            ClearColor = new MTLClearColor(0, 0, 0, 0),
            Delegate = this,
        };
        View.AddSubview(view);
        using var descriptor = new TCTouchControllerDescriptor(view);
        var controls = new TCTouchController(descriptor) { Size = bounds.Size, DrawableSize = view.DrawableSize };
        _places = new PadLayoutFrame(
            PadLayout.Standard, bounds.Width, bounds.Height, safe.Left, safe.Top, safe.Right, safe.Bottom);
        foreach (var place in _places.Elements)
        {
            var center = new CGPoint(place.Center.X, place.Center.Y);
            var drawn = new CGSize(place.Drawn.Width, place.Drawn.Height);
            switch (place.Element.Kind)
            {
                case PadElementKind.Stick:
                    AddStick(controls, place.Element.Side == PadSide.Left, center, drawn);
                    break;
                case PadElementKind.DPad:
                    AddPad(controls, center, drawn);
                    break;
                default:
                    AddButton(controls, place.Element, center, drawn);
                    break;
            }
        }

        controls.Connect();
        _controls = controls;
        foreach (var control in controls.Controls)
        {
            var (at, size) = (control.Position, control.Size);
            _say($"seen: touch: {control.Label.Name} at {at.X:0},{at.Y:0} with {size.Width:0}x{size.Height:0}");
        }
    }

    private static void AddStick(TCTouchController controls, bool isLeft, CGPoint center, CGSize drawn)
    {
        var stick = new CGSize(drawn.Width / 2, drawn.Height / 2);
        using var descriptor = new TCThumbstickDescriptor
        {
            Label = isLeft ? TCControlLabel.LeftThumbstick : TCControlLabel.RightThumbstick,
            Anchor = TCControlLayoutAnchor.TopLeft,
            AnchorCoordinateSystem = TCControlLayoutAnchorCoordinateSystem.Absolute,
            Offset = center,
            Size = drawn,
            StickSize = stick,
            ColliderShape = TCColliderShape.Circle,
            BackgroundContents = TCControlContents.CreateThumbstickBackgroundContents(drawn, controls),
            StickContents = TCControlContents.CreateThumbstickStickContents(stick, controls),
        };
        _ = controls.AddThumbstick(descriptor);
    }

    private static void AddPad(TCTouchController controls, CGPoint center, CGSize drawn)
    {
        var size = new CGSize(drawn.Width / 3, drawn.Height / 3);
        TCControlContents contentsOf(TCControlContentsDpadDirection direction) => TCControlContents.CreateDirectionPadContents(
            TCControlLabel.DirectionPad, size, TCControlContentsDpadElementStyle.Circle, direction, controls);
        using var descriptor = new TCDirectionPadDescriptor
        {
            CompositeLabel = TCControlLabel.DirectionPad,
            Anchor = TCControlLayoutAnchor.TopLeft,
            AnchorCoordinateSystem = TCControlLayoutAnchorCoordinateSystem.Absolute,
            Offset = center,
            Size = drawn,
            Radial = true,
            UpContents = contentsOf(TCControlContentsDpadDirection.Up),
            DownContents = contentsOf(TCControlContentsDpadDirection.Down),
            LeftContents = contentsOf(TCControlContentsDpadDirection.Left),
            RightContents = contentsOf(TCControlContentsDpadDirection.Right),
        };
        _ = controls.AddDirectionPad(descriptor);
    }

    private static void AddButton(TCTouchController controls, PadElement element, CGPoint center, CGSize drawn)
    {
        var (label, image) = element.Id switch
        {
            "a" => (TCControlLabel.ButtonA, "a.circle"),
            "b" => (TCControlLabel.ButtonB, "b.circle"),
            "x" => (TCControlLabel.ButtonX, "x.circle"),
            "y" => (TCControlLabel.ButtonY, "y.circle"),
            "lb" => (TCControlLabel.ButtonLeftShoulder, "lb.button.roundedbottom.horizontal"),
            "rb" => (TCControlLabel.ButtonRightShoulder, "rb.button.roundedbottom.horizontal"),
            "lt" => (TCControlLabel.ButtonLeftTrigger, "lt.button.roundedtop.horizontal"),
            "rt" => (TCControlLabel.ButtonRightTrigger, "rt.button.roundedtop.horizontal"),
            "view" => (TCControlLabel.ButtonOptions, "rectangle.on.rectangle"),
            "menu" => (TCControlLabel.ButtonMenu, "line.3.horizontal"),
            "l3" => (TCControlLabel.LeftThumbstickButton, "l.joystick.press.down"),
            _ => (TCControlLabel.RightThumbstickButton, "r.joystick.press.down"),
        };
        var shape = drawn.Width > drawn.Height
            ? TCControlContentsButtonShape.Rect
            : TCControlContentsButtonShape.Circle;
        using var descriptor = new TCButtonDescriptor
        {
            Label = label,
            Anchor = TCControlLayoutAnchor.TopLeft,
            AnchorCoordinateSystem = TCControlLayoutAnchorCoordinateSystem.Absolute,
            Offset = center,
            Size = drawn,
            ColliderShape = drawn.Width > drawn.Height ? TCColliderShape.Rect : TCColliderShape.Circle,
            Contents = TCControlContents.CreateButtonContents(image, drawn, shape, controls),
        };
        _ = controls.AddButton(descriptor);
    }

    // What a game would get from two thumbs and a finger.
    private async Task PressAsync()
    {
        var controls = _controls!;
        var controller = controls.Controller;
        _say($"seen: touch: connected {controls.Connected}, {GCController.Controllers.Length} controllers, category "
            + $"{controller.ProductCategory}, the extended profile {controller.ExtendedGamepad is not null}");
        if (controller.ExtendedGamepad is not { } pad)
        {
            return;
        }

        var (left, right) = (Center("left-stick"), Center("right-stick"));
        var (a, b, trigger) = (Center("a"), Center("b"), Center("rt"));
        var radius = _places!.Elements.First(place => place.Element.Id == "left-stick").Drawn.Width / 2;
        controls.HandleTouchBegan(left, 0);
        foreach (var share in (double[])[0.05, 0.1, 0.2, 0.5, 0.8, 1, 1.5])
        {
            controls.HandleTouchMoved(new CGPoint(left.X + (radius * share), left.Y), 0);
            await Task.Delay(100);
            _say($"seen: touch: the left stick at {share} of its radius gives {pad.LeftThumbstick.XAxis.Value:0.00}");
        }

        controls.HandleTouchBegan(right, 1);
        controls.HandleTouchMoved(new CGPoint(right.X, right.Y - radius), 1);
        controls.HandleTouchBegan(a, 2);
        await Task.Delay(100);
        _say($"seen: touch: three at once: left {pad.LeftThumbstick.XAxis.Value:0.00}, right "
            + $"{pad.RightThumbstick.YAxis.Value:0.00}, A {pad.ButtonA.IsPressed}");
        controls.HandleTouchMoved(b, 2);
        await Task.Delay(100);
        _say($"seen: touch: the finger slid from A to B: A {pad.ButtonA.IsPressed}, B {pad.ButtonB.IsPressed}");
        controls.HandleTouchEnded(b, 2);
        controls.HandleTouchBegan(trigger, 3);
        await Task.Delay(100);
        _say($"seen: touch: the right trigger {pad.RightTrigger.Value:0.00}");
        controls.HandleTouchEnded(trigger, 3);
        controls.HandleTouchEnded(right, 1);
        controls.HandleTouchEnded(left, 0);
        await Task.Delay(100);
        _say($"seen: touch: all lifted: left {pad.LeftThumbstick.XAxis.Value:0.00}, right "
            + $"{pad.RightThumbstick.YAxis.Value:0.00}, A {pad.ButtonA.IsPressed}, B {pad.ButtonB.IsPressed}");
        await Task.Delay(1000);
        _say($"seen: touch: {_drawn} drawings took {_drawing.Elapsed.TotalMilliseconds / Math.Max(1, _drawn):0.00} ms each");

        // The picture shows a stick that is pushed and a button that is pressed.
        controls.HandleTouchBegan(left, 4);
        controls.HandleTouchMoved(new CGPoint(left.X + (radius * 0.7), left.Y - (radius * 0.7)), 4);
        controls.HandleTouchBegan(a, 5);
    }

    private CGPoint Center(string id)
    {
        var center = _places!.Elements.First(place => place.Element.Id == id).Center;
        return new CGPoint(center.X, center.Y);
    }
}
