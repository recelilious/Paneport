// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Paneport.Core.Input;

namespace Paneport.UI.Input;

/// <summary>
/// A drawing of a controller that shows a gamepad's state (docs/design/input.md section 11): buttons
/// light up, sticks move and triggers fill. It is the on-screen gamepad's standard layout, drawn by the
/// same controls, and takes no input. It is as wide as it may be, and its light outlines want a dark
/// plate behind them. A screen reader passes over it, so the page has to give the state in words too.
/// </summary>
public sealed class PadDiagram : Panel
{
    /// <summary>Defines the <see cref="State"/> property.</summary>
    public static readonly StyledProperty<PadState> StateProperty =
        AvaloniaProperty.Register<PadDiagram, PadState>(nameof(State));

    // The width over the height: close to that of the narrowest frame of the standard layout, in which
    // its controls lie as near to each other as on a controller.
    private const double Aspect = 2;

    /// <summary>Creates the drawing.</summary>
    public PadDiagram()
    {
        IsHitTestVisible = false;
        foreach (var element in PadLayout.Standard.Elements)
        {
            // The names alone, without what is pressed, would be 15 stops that say nothing.
            var view = new PadElementView(element);
            AutomationProperties.SetAccessibilityView(view, AccessibilityView.Raw);
            Children.Add(view);
        }
    }

    /// <summary>Gets or sets what the drawing shows.</summary>
    public PadState State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : MinWidth;
        return new Size(width, width / Aspect);
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize)
    {
        var frame = new PadLayoutFrame(PadLayout.Standard, finalSize.Width, finalSize.Height);
        for (var index = 0; index < Children.Count; index++)
        {
            var place = frame.Elements[index];
            ((PadElementView)Children[index]).Place(place);
            Children[index].Arrange(new Rect(place.Hit.Left, place.Hit.Top, place.Hit.Width, place.Hit.Height));
        }

        return finalSize;
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        ArgumentNullException.ThrowIfNull(change);
        if (change.Property == StateProperty)
        {
            // Each control is drawn again only when what it shows has changed.
            foreach (var child in Children)
            {
                var view = (PadElementView)child;
                view.Show(PadElementState.Of(view.Element, State));
            }
        }
    }
}
