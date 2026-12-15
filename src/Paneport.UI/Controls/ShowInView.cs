// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Paneport.UI.Controls;

/// <summary>
/// Scrolls a control into view each time it becomes visible, as a question does that opens below the
/// button that asked it and may lie below the screen.
/// </summary>
public static class ShowInView
{
    /// <summary>Whether the control is scrolled into view when it becomes visible.</summary>
    public static readonly AttachedProperty<bool> WhenShownProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("WhenShown", typeof(ShowInView));

    static ShowInView() =>
        Visual.IsVisibleProperty.Changed.AddClassHandler<Control>((control, change) =>
        {
            if (change.NewValue is true && GetWhenShown(control))
            {
                // After the layout pass that gives the control its place.
                Dispatcher.UIThread.Post(() => control.BringIntoView(), DispatcherPriority.Loaded);
            }
        });

    /// <summary>Gets whether the control is scrolled into view when it becomes visible.</summary>
    /// <param name="control">The control.</param>
    /// <returns>The value.</returns>
    public static bool GetWhenShown(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return control.GetValue(WhenShownProperty);
    }

    /// <summary>Sets whether the control is scrolled into view when it becomes visible.</summary>
    /// <param name="control">The control.</param>
    /// <param name="value">The value.</param>
    public static void SetWhenShown(Control control, bool value)
    {
        ArgumentNullException.ThrowIfNull(control);
        control.SetValue(WhenShownProperty, value);
    }
}
