// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;

namespace Paneport.UI.Views;

/// <summary>
/// The content of the overlay view's root: the opaque shell, or an overlay over the game view
/// (docs/design/game-view-and-overlay.md section 2). It has no background, so in the overlay state
/// it draws and catches nothing of its own.
/// </summary>
public sealed class ScreenView : Panel
{
    private readonly Border _shell;
    private Control? _overlay;

    /// <summary>Makes the view in the shell state.</summary>
    /// <param name="shell">The shell's view.</param>
    public ScreenView(Control shell)
    {
        ArgumentNullException.ThrowIfNull(shell);

        // The class gives the border the theme's region brush through the style in App.axaml.
        _shell = new Border { Child = shell };
        _shell.Classes.Add("shell");
        Children.Add(_shell);
    }

    /// <summary>Gets or sets the padding of the shell, which is the screen's safe area.</summary>
    public Thickness SafeArea
    {
        get => _shell.Padding;
        set => _shell.Padding = value;
    }

    /// <summary>
    /// Gets or sets the overlay. Non-null hides the shell and shows the overlay; null shows the shell.
    /// </summary>
    public Control? Overlay
    {
        get => _overlay;
        set
        {
            if (ReferenceEquals(_overlay, value))
            {
                return;
            }

            if (_overlay is not null)
            {
                Children.Remove(_overlay);
            }

            _overlay = value;
            if (value is not null)
            {
                Children.Add(value);
            }

            _shell.IsVisible = value is null;
        }
    }

    /// <summary>Gets whether the overlay is shown instead of the shell.</summary>
    public bool IsOverlayShown => _overlay is not null;
}
