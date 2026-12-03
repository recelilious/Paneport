// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Paneport.DeviceTest;

// The Avalonia overlay of the gate page (game-view-and-overlay.md section 8, L2 steps 3 to 10),
// built in code and free of iOS types, so that the UI tests compile it. It lies over the game
// view, which draws the pattern, and has no background of its own: only its controls take
// touches. The probe panels and the readouts set IsHitTestVisible to false, and the readouts sit on
// an opaque dark plate of their own, so that they can be read over the moving pattern. Every part
// is placed by OverlayGateLayout, in points that the pixel scale turns into whole pixels.
internal sealed class OverlayGateView : Panel
{
    private const double DefaultScale = 1;
    private const double KnobFraction = 1.0 / 3;
    private const double TickerRange = 24;
    private const double TickerPeriodSeconds = 1.5;

    private static readonly IBrush s_plate = new ImmutableSolidColorBrush(Color.FromRgb(16, 16, 16));
    private static readonly IBrush s_text = new ImmutableSolidColorBrush(Color.FromRgb(240, 240, 240));
    private static readonly IBrush s_stickFill = new ImmutableSolidColorBrush(Color.FromArgb(200, 24, 24, 24));
    private static readonly IBrush s_stickLine = new ImmutableSolidColorBrush(Color.FromRgb(200, 200, 200));
    private static readonly IBrush s_knob = new ImmutableSolidColorBrush(Color.FromRgb(90, 190, 255));
    private static readonly IBrush s_ticker = new ImmutableSolidColorBrush(Color.FromRgb(60, 255, 120));

    private static readonly string[] s_buttonNames = ["A", "B", "C", "D"];

    private readonly Canvas _board = new();
    private readonly List<(Border Panel, BoardPanel Probe)> _probes = [];
    private readonly Border _frameRatePlate;
    private readonly TextBlock _frameRateText;
    private readonly Border _countersPlate;
    private readonly TextBlock _countersText;
    private readonly Border _logPlate;
    private readonly TextBlock _logText;
    private readonly Button[] _buttons = new Button[4];
    private readonly int[] _counts = new int[4];
    private readonly Border _stick;
    private readonly Border _knob;
    private readonly TranslateTransform _knobMove = new();
    private readonly ToggleButton _animate;
    private readonly Button _reset;
    private readonly Button _done;
    private readonly Border _ticker;
    private readonly TranslateTransform _tickerMove = new();
    private IPointer? _stickPointer;
    private bool _frameScheduled;
    private (Size Size, Thickness Safe, double Scale)? _laidOut;

    public OverlayGateView()
    {
        // The view itself has no background and so catches nothing.
        _frameRateText = ReadoutText();
        _countersText = ReadoutText();
        _logText = ReadoutText();
        _ticker = new Border
        {
            Width = 8,
            Height = 8,
            CornerRadius = new CornerRadius(4),
            Background = s_ticker,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            RenderTransform = _tickerMove,
        };
        _frameRatePlate = Plate(new Grid { Children = { _frameRateText, _ticker } });
        _countersPlate = Plate(_countersText);
        _logPlate = Plate(_logText);

        foreach (var region in OverlayBoard.Regions)
        {
            if (region.Panel is not { } probe)
            {
                continue;
            }

            var panel = new Border
            {
                IsHitTestVisible = false,
                Background = new ImmutableSolidColorBrush(Color.FromArgb(probe.Alpha, probe.Color.R, probe.Color.G, probe.Color.B)),
            };
            _board.Children.Add(panel);
            _probes.Add((panel, probe));
        }

        for (var i = 0; i < _buttons.Length; i++)
        {
            var index = i;
            var button = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
            button.Click += (_, _) =>
            {
                _counts[index]++;
                ShowCount(index);
            };
            _buttons[i] = button;
            ShowCount(i);
        }

        _knob = new Border
        {
            IsHitTestVisible = false,
            Background = s_knob,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransform = _knobMove,
        };
        _stick = new Border
        {
            Background = s_stickFill,
            BorderBrush = s_stickLine,
            BorderThickness = new Thickness(2),
            Child = _knob,
        };
        _stick.PointerPressed += OnStickPressed;
        _stick.PointerMoved += OnStickMoved;
        _stick.PointerReleased += (_, e) => ReleaseStick(e.Pointer);
        _stick.PointerCaptureLost += (_, e) => ReleaseStick(e.Pointer);

        _animate = new ToggleButton { Content = "Animate", HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        _animate.IsCheckedChanged += (_, _) => OnAnimateChanged();
        _reset = new Button { Content = "Reset", HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        _reset.Click += (_, _) =>
        {
            ResetCounts();
            ResetRequested?.Invoke(this, EventArgs.Empty);
        };
        _done = new Button { Content = "Done", HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        _done.Click += (_, _) => DoneRequested?.Invoke(this, EventArgs.Empty);

        // The probe board lies under the readouts and the controls.
        Children.Add(_board);
        Children.Add(_frameRatePlate);
        Children.Add(_countersPlate);
        Children.Add(_logPlate);
        foreach (var button in _buttons)
        {
            Children.Add(button);
        }

        Children.Add(_stick);
        Children.Add(_animate);
        Children.Add(_reset);
        Children.Add(_done);

        // Avalonia's own pointer-move rate, whatever else handled the event.
        AddHandler(PointerMovedEvent, OnAnyPointerMoved, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnAnyPointerEnded, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
    }

    // Raised when the layout changed, so that the renderer places the board and the checkerboard
    // the same way.
    public event EventHandler? LayoutChanged;

    public event EventHandler? DoneRequested;

    public event EventHandler? ResetRequested;

    // The safe area in points, which the controller of the screen reports.
    public Thickness SafeArea
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            InvalidateMeasure();
        }
    }

    // Pixels per point; null takes the root's. The UI tests set it, because the headless root's
    // scale is 1.
    public double? ScaleOverride
    {
        get;
        set
        {
            field = value;
            InvalidateMeasure();
        }
    }

    public OverlayGateLayout? Layout { get; private set; }

    public MoveRateMeter PointerMoves { get; } = new();

    public MoveRateMeter AnimationFrames { get; } = new();

    public IReadOnlyList<int> ButtonCounts => _counts;

    public bool AnimateOn => _animate.IsChecked == true;

    // The knob's offset from the stick's center, in points.
    public Vector StickOffset { get; private set; }

    // The rectangle of each probe panel as drawn, in the coordinates of this view.
    public IReadOnlyList<(BoardPanel Probe, Border Panel, Rect Bounds)> ProbeBounds =>
    [
        .. _probes.Select(pair => (pair.Probe, pair.Panel, new Rect(
            (_board.Bounds.X + pair.Panel.Bounds.X),
            (_board.Bounds.Y + pair.Panel.Bounds.Y),
            pair.Panel.Bounds.Width,
            pair.Panel.Bounds.Height))),
    ];

    public void SetFrameRateText(string text) => _frameRateText.Text = text;

    public void SetCountersText(string text) => _countersText.Text = text;

    public void SetLogLines(IReadOnlyList<string> lines) => _logText.Text = string.Join('\n', lines);

    public void ResetCounts()
    {
        for (var i = 0; i < _counts.Length; i++)
        {
            _counts[i] = 0;
            ShowCount(i);
        }
    }

    // Moves the knob for a finger at a point in the stick's coordinates, held inside the stick.
    public void MoveStick(Point position)
    {
        var size = _stick.Bounds.Size;
        var center = new Point(size.Width / 2, size.Height / 2);
        var reach = Math.Max(0, (Math.Min(size.Width, size.Height) - _knob.Width) / 2);
        var offset = new Vector(position.X - center.X, position.Y - center.Y);
        var length = Math.Sqrt((offset.X * offset.X) + (offset.Y * offset.Y));
        if (length > reach && length > 0)
        {
            offset = new Vector(offset.X / length * reach, offset.Y / length * reach);
        }

        StickOffset = offset;
        _knobMove.X = offset.X;
        _knobMove.Y = offset.Y;
    }

    public void CenterStick()
    {
        StickOffset = default;
        _knobMove.X = 0;
        _knobMove.Y = 0;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // The root's scale is known only now.
        InvalidateMeasure();
        if (AnimateOn)
        {
            ScheduleFrame();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = new Size(
            double.IsFinite(availableSize.Width) ? availableSize.Width : 0,
            double.IsFinite(availableSize.Height) ? availableSize.Height : 0);
        var layout = Update(size);
        foreach (var (control, rect) in Placements(layout))
        {
            control.Measure(new Size(rect.Width, rect.Height));
        }

        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var layout = Update(finalSize);
        foreach (var (control, rect) in Placements(layout))
        {
            control.Arrange(rect);
        }

        return finalSize;
    }

    private static Border Plate(Control content) => new()
    {
        IsHitTestVisible = false,
        Background = s_plate,
        Padding = new Thickness(4),
        ClipToBounds = true,
        Child = content,
    };

    private static TextBlock ReadoutText() => new()
    {
        Foreground = s_text,
        FontSize = 12,
        TextWrapping = TextWrapping.NoWrap,
    };

    // Works out the layout for a size when the size, the safe area or the scale changed.
    private OverlayGateLayout Update(Size size)
    {
        var scale = ScaleOverride ?? TopLevel.GetTopLevel(this)?.RenderScaling ?? DefaultScale;
        var key = (size, SafeArea, scale);
        if (Layout is { } current && _laidOut == key)
        {
            return current;
        }

        _laidOut = key;
        var layout = OverlayGateLayout.Compute(size.Width, size.Height, SafeArea.Left, SafeArea.Top, SafeArea.Right, SafeArea.Bottom, scale);
        Layout = layout;
        _logText.MaxLines = layout.LogLines;
        ArrangeBoard(layout);
        LayoutChanged?.Invoke(this, EventArgs.Empty);
        return layout;
    }

    // Every child with its rectangle in points. The board's host takes the board's rectangle, and
    // the probe panels are placed inside it when it is arranged.
    private List<(Control Control, Rect Rect)> Placements(OverlayGateLayout layout)
    {
        List<(Control, Rect)> placements =
        [
            (_board, ToRect(layout, layout.Board)),
            (_frameRatePlate, ToRect(layout, layout.FrameRate)),
            (_countersPlate, ToRect(layout, layout.Counters)),
            (_logPlate, ToRect(layout, layout.Log)),
            (_stick, ToRect(layout, layout.Stick)),
            (_animate, ToRect(layout, layout.Animate)),
            (_reset, ToRect(layout, layout.Reset)),
            (_done, ToRect(layout, layout.Done)),
        ];
        for (var i = 0; i < _buttons.Length; i++)
        {
            placements.Add((_buttons[i], ToRect(layout, layout.Buttons[i])));
        }

        var knob = Math.Round(layout.Stick.Width / layout.Scale * KnobFraction);
        _knob.Width = knob;
        _knob.Height = knob;
        _knob.CornerRadius = new CornerRadius(knob / 2);
        _stick.CornerRadius = new CornerRadius(layout.Stick.Width / layout.Scale / 2);
        return placements;
    }

    // The probe panels from the board's regions, each at its module rectangle, with the corner
    // radius in modules turned into points.
    private void ArrangeBoard(OverlayGateLayout layout)
    {
        var module = layout.ModulePixels / layout.Scale;
        foreach (var (panel, probe) in _probes)
        {
            panel.Width = probe.Bounds.Width * module;
            panel.Height = probe.Bounds.Height * module;
            panel.CornerRadius = new CornerRadius(probe.CornerRadius * module);
            Canvas.SetLeft(panel, probe.Bounds.X * module);
            Canvas.SetTop(panel, probe.Bounds.Y * module);
        }
    }

    private static Rect ToRect(OverlayGateLayout layout, PixelRect rect)
    {
        var points = layout.ToPoints(rect);
        return new Rect(points.X, points.Y, points.Width, points.Height);
    }

    private void ShowCount(int index) => _buttons[index].Content = $"{s_buttonNames[index]}: {_counts[index]}";

    private void OnStickPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_stickPointer is not null)
        {
            return;
        }

        _stickPointer = e.Pointer;
        e.Pointer.Capture(_stick);
        MoveStick(e.GetPosition(_stick));
        e.Handled = true;
    }

    private void OnStickMoved(object? sender, PointerEventArgs e)
    {
        if (ReferenceEquals(e.Pointer, _stickPointer))
        {
            MoveStick(e.GetPosition(_stick));
        }
    }

    private void ReleaseStick(IPointer pointer)
    {
        if (!ReferenceEquals(pointer, _stickPointer))
        {
            return;
        }

        _stickPointer = null;
        CenterStick();
    }

    private void OnAnyPointerMoved(object? sender, PointerEventArgs e) =>
        PointerMoves.Add(e.Pointer.Id, e.Timestamp / 1000.0);

    private void OnAnyPointerEnded(object? sender, PointerEventArgs e) => PointerMoves.End(e.Pointer.Id);

    private void OnAnimateChanged()
    {
        if (AnimateOn)
        {
            ScheduleFrame();
        }
        else
        {
            AnimationFrames.End();
            _tickerMove.X = 0;
        }
    }

    // Avalonia's own animation frames: each callback asks for the next one while the toggle is on.
    private void ScheduleFrame()
    {
        if (_frameScheduled || TopLevel.GetTopLevel(this) is not { } top)
        {
            return;
        }

        _frameScheduled = true;
        top.RequestAnimationFrame(OnAnimationFrame);
    }

    private void OnAnimationFrame(TimeSpan time)
    {
        _frameScheduled = false;
        if (!AnimateOn)
        {
            return;
        }

        AnimationFrames.Add(0, time.TotalSeconds);
        var phase = time.TotalSeconds / TickerPeriodSeconds * 2 * Math.PI;
        _tickerMove.X = -(Math.Sin(phase) + 1) / 2 * TickerRange;
        ScheduleFrame();
    }
}
