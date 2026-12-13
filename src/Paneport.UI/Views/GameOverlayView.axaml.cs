// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Paneport.Core.ViewModels;

namespace Paneport.UI.Views;

/// <summary>
/// The overlay over a running game: the on-screen gamepad, the HUD, the menu button and the
/// in-game menu.
/// </summary>
/// <remarks>Its data context is a <see cref="GameOverlayViewModel"/>.</remarks>
public sealed partial class GameOverlayView : UserControl
{
    /// <summary>Defines the <see cref="SafeArea"/> property.</summary>
    public static readonly StyledProperty<Thickness> SafeAreaProperty =
        AvaloniaProperty.Register<GameOverlayView, Thickness>(nameof(SafeArea));

    // What the HUD and the menu button keep from the screen's edges at the least, and the space
    // that they keep beyond the safe area.
    private static readonly Thickness s_hudMinimum = new(48, 8);
    private static readonly Thickness s_buttonMinimum = new(8, 8, 48, 8);
    private const double BeyondSafeArea = 8;

    // The HUD stays between the bumpers: in the standard layout that gap is at least 0.47 of the
    // safe width, whatever the aspect ratio. A longer line wraps.
    private const double HudShareOfWidth = 0.47;

    /// <summary>Creates the overlay.</summary>
    public GameOverlayView()
    {
        InitializeComponent();
        Gamepad.StateChanged += OnGamepadChanged;
        PlaceFixedControls();
    }

    /// <summary>
    /// Gets or sets the safe area of the screen. The on-screen gamepad, the HUD and the menu button
    /// keep out of it; the menu covers the whole screen. The iOS head sets it.
    /// </summary>
    public Thickness SafeArea
    {
        get => GetValue(SafeAreaProperty);
        set => SetValue(SafeAreaProperty, value);
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        ArgumentNullException.ThrowIfNull(change);
        if (change.Property == SafeAreaProperty || change.Property == BoundsProperty)
        {
            PlaceFixedControls();
        }
    }

    private void PlaceFixedControls()
    {
        var safe = SafeArea;
        Gamepad.SafeArea = safe;
        var top = Math.Max(s_hudMinimum.Top, safe.Top + BeyondSafeArea);
        Hud.Margin = new Thickness(
            Math.Max(s_hudMinimum.Left, safe.Left + BeyondSafeArea),
            top,
            Math.Max(s_hudMinimum.Right, safe.Right + BeyondSafeArea),
            s_hudMinimum.Bottom);
        Hud.MaxWidth = Math.Max(0, (Bounds.Width - safe.Left - safe.Right) * HudShareOfWidth);
        MenuButton.Margin = new Thickness(
            s_buttonMinimum.Left,
            top,
            Math.Max(s_buttonMinimum.Right, safe.Right + BeyondSafeArea),
            s_buttonMinimum.Bottom);
    }

    private void OnGamepadChanged(object? sender, EventArgs e) =>
        (DataContext as GameOverlayViewModel)?.UpdateGamepad(Gamepad.State);
}
