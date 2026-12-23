// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Paneport.Core.Input;
using Paneport.Core.ViewModels;

namespace Paneport.UI.Views;

/// <summary>
/// The Input check page: a drawing of each connected controller, and lines for the keyboard, the mouse
/// and the fingers on its touch area.
/// </summary>
/// <remarks>Its data context is a <see cref="InputCheckViewModel"/>.</remarks>
public sealed partial class InputCheckPage : UserControl
{
    private TopLevel? _topLevel;

    /// <summary>Creates the page.</summary>
    public InputCheckPage()
    {
        InitializeComponent();
        TouchArea.PointerPressed += OnTouchBegan;
        TouchArea.PointerMoved += (_, e) => Report(e, TouchPhase.Moved);
        TouchArea.PointerReleased += (_, e) => Report(e, TouchPhase.Ended);
        TouchArea.PointerCaptureLost += OnCaptureLost;
    }

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // On the way down from the top level, so that a key does nothing wherever the focus is: not on
        // the Back button and not in the navigation bar.
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        _topLevel?.AddHandler(KeyUpEvent, OnKey, RoutingStrategies.Tunnel);
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _topLevel?.RemoveHandler(KeyDownEvent, OnKey);
        _topLevel?.RemoveHandler(KeyUpEvent, OnKey);
        _topLevel = null;
    }

    private void OnKey(object? sender, KeyEventArgs e) => e.Handled |= DataContext is InputCheckViewModel { HoldsKeys: true };

    // The page would otherwise scroll with the finger and take it away from the area.
    private void OnTouchBegan(object? sender, PointerPressedEventArgs e)
    {
        if (e.Pointer.Type != PointerType.Mouse)
        {
            e.PreventGestureRecognition();
            e.Pointer.Capture(TouchArea);
            Report(e, TouchPhase.Began);
        }
    }

    // A capture that is lost is the end of the finger here. After a lift it comes too and finds nothing.
    private void OnCaptureLost(object? sender, PointerCaptureLostEventArgs e) =>
        (DataContext as InputCheckViewModel)?.Touch((uint)e.Pointer.Id, TouchPhase.Cancelled, 0, 0);

    // A mouse has its own line, as a game gets it once and not as a finger too.
    private void Report(PointerEventArgs e, TouchPhase phase)
    {
        if (e.Pointer.Type == PointerType.Mouse || DataContext is not InputCheckViewModel page)
        {
            return;
        }

        var place = e.GetPosition(TouchArea);
        page.Touch((uint)e.Pointer.Id, phase, place.X / TouchArea.Bounds.Width, place.Y / TouchArea.Bounds.Height);
        e.Handled = true;
    }
}
