// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Paneport.Core.Input;

namespace Paneport.UI.Input;

/// <summary>
/// The on-screen gamepad over a game (docs/design/input.md section 8). It holds one lightweight
/// control for each element of a <see cref="PadLayout"/>, places them from its own size and the
/// safe area, and turns the touches on them into a <see cref="PadState"/> through
/// <see cref="PadTouches"/>. A touch outside every element's hit area is not hit at all, so the
/// pass-through rule gives it to the game view; inside one it is hit even where nothing is drawn.
/// </summary>
public sealed class OnScreenGamepad : Panel
{
    /// <summary>Defines the <see cref="SafeArea"/> property.</summary>
    public static readonly StyledProperty<Thickness> SafeAreaProperty =
        AvaloniaProperty.Register<OnScreenGamepad, Thickness>(nameof(SafeArea));

    /// <summary>Defines the <see cref="Palette"/> property.</summary>
    public static readonly StyledProperty<PadPalette> PaletteProperty =
        AvaloniaProperty.Register<OnScreenGamepad, PadPalette>(nameof(Palette), PadPalette.Plain);

    /// <summary>Defines the <see cref="IsSuspended"/> property.</summary>
    public static readonly StyledProperty<bool> IsSuspendedProperty =
        AvaloniaProperty.Register<OnScreenGamepad, bool>(nameof(IsSuspended));

    private readonly Dictionary<long, IPointer> _captured = [];
    private readonly Dictionary<string, PadElementView> _views = [];
    private PadLayout _layout = PadLayout.Standard;
    private PadTouches _touches;
    private PadState _reported;
    private (Size Size, Thickness SafeArea)? _placedFor;

    static OnScreenGamepad()
    {
        AffectsArrange<OnScreenGamepad>(SafeAreaProperty);
    }

    /// <summary>Creates the gamepad with the standard layout.</summary>
    public OnScreenGamepad()
    {
        _touches = new PadTouches(new PadLayoutFrame(_layout, 0, 0));
        _touches.ElementsChanged += OnElementsChanged;
        Build();
    }

    /// <summary>Raised once after a touch changed <see cref="State"/>.</summary>
    public event EventHandler? StateChanged;

    /// <summary>Gets or sets the safe area of the screen, which the controls keep out of.</summary>
    public Thickness SafeArea
    {
        get => GetValue(SafeAreaProperty);
        set => SetValue(SafeAreaProperty, value);
    }

    /// <summary>Gets or sets the colors and widths.</summary>
    public PadPalette Palette
    {
        get => GetValue(PaletteProperty);
        set => SetValue(PaletteProperty, value);
    }

    /// <summary>
    /// Gets or sets whether the gamepad lets go of every touch and takes none, as while the menu
    /// is open.
    /// </summary>
    public bool IsSuspended
    {
        get => GetValue(IsSuspendedProperty);
        set => SetValue(IsSuspendedProperty, value);
    }

    /// <summary>Gets or sets the layout. Setting it lets go of every touch.</summary>
    public PadLayout Layout
    {
        get => _layout;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(value, _layout))
            {
                return;
            }

            Reset();
            _touches.ElementsChanged -= OnElementsChanged;
            _layout = value;
            _touches = new PadTouches(new PadLayoutFrame(_layout, 0, 0));
            _touches.ElementsChanged += OnElementsChanged;
            Children.Clear();
            _views.Clear();
            Build();
            _placedFor = null;
            InvalidateArrange();
        }
    }

    /// <summary>Gets the state of the gamepad that the touches make.</summary>
    public PadState State => _touches.State;

    /// <summary>Gets the layout as it lies on the screen now.</summary>
    public PadLayoutFrame Frame => _touches.Frame;

    /// <summary>Lets go of every touch, so that the state is neutral. A change is reported.</summary>
    public void Reset()
    {
        ReleaseCaptures();
        _touches.Reset();
        Report();
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize)
    {
        var inset = SafeArea;
        if (_placedFor is not { } placed || placed.Size != finalSize || placed.SafeArea != inset)
        {
            // A finger that was down while the controls moved has no control under it any more.
            ReleaseCaptures();
            _placedFor = (finalSize, inset);
            _touches.SetFrame(new PadLayoutFrame(_layout, finalSize.Width, finalSize.Height, inset.Left, inset.Top, inset.Right, inset.Bottom));
            foreach (var place in _touches.Frame.Elements)
            {
                _views[place.Element.Id].Place(place);
            }

            Report();
        }

        foreach (var place in _touches.Frame.Elements)
        {
            var hit = place.Hit;
            _views[place.Element.Id].Arrange(new Rect(hit.Left, hit.Top, hit.Width, hit.Height));
        }

        return finalSize;
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        ArgumentNullException.ThrowIfNull(change);
        if (change.Property == PaletteProperty)
        {
            foreach (var view in _views.Values)
            {
                view.Paint(Palette);
            }
        }
        else if ((change.Property == IsSuspendedProperty && IsSuspended)
            || (change.Property == IsVisibleProperty && !IsVisible)
            || (change.Property == IsEnabledProperty && !IsEnabled))
        {
            Reset();
        }
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Reset();
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        ArgumentNullException.ThrowIfNull(e);
        var point = e.GetCurrentPoint(this);
        if (IsSuspended || point.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
        {
            return;
        }

        var id = e.Pointer.Id;
        if (!_touches.Began(id, point.Position.X, point.Position.Y))
        {
            return;
        }

        _captured[id] = e.Pointer;
        e.Pointer.Capture(this);
        e.Handled = true;
        Report();
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        ArgumentNullException.ThrowIfNull(e);
        if (!_captured.ContainsKey(e.Pointer.Id))
        {
            return;
        }

        // The newest position is enough: the state is the finger's place now.
        var position = e.GetPosition(this);
        _touches.Moved(e.Pointer.Id, position.X, position.Y);
        e.Handled = true;
        Report();
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        ArgumentNullException.ThrowIfNull(e);
        if (!_captured.Remove(e.Pointer.Id))
        {
            return;
        }

        _touches.Ended(e.Pointer.Id);
        e.Pointer.Capture(null);
        e.Handled = true;
        Report();
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        ArgumentNullException.ThrowIfNull(e);

        // A capture that something else took, or that the system took away, counts as lifted.
        if (_captured.Remove(e.Pointer.Id))
        {
            _touches.Cancelled(e.Pointer.Id);
            Report();
        }
    }

    private void Build()
    {
        foreach (var element in _layout.Elements)
        {
            var view = new PadElementView(element);
            view.Paint(Palette);
            _views[element.Id] = view;
            Children.Add(view);
        }
    }

    private void OnElementsChanged(object? sender, PadElementsChangedEventArgs e)
    {
        // Only the controls that changed are drawn again.
        foreach (var element in e.Elements)
        {
            _views[element.Id].Show(_touches.ShownBy(element));
        }
    }

    private void ReleaseCaptures()
    {
        if (_captured.Count == 0)
        {
            return;
        }

        var pointers = _captured.Values.ToArray();
        _captured.Clear();
        foreach (var pointer in pointers)
        {
            pointer.Capture(null);
        }
    }

    // One report for a touch call, and none when the touch left the state as it was.
    private void Report()
    {
        if (_touches.State == _reported)
        {
            return;
        }

        _reported = _touches.State;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
