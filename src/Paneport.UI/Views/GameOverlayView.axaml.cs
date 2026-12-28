// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Paneport.Core.Input;
using Paneport.Core.ViewModels;

namespace Paneport.UI.Views;

/// <summary>
/// The part of the overlay over a running game that Avalonia draws, which is the on-screen gamepad.
/// </summary>
/// <remarks>Its data context is a <see cref="GameOverlayViewModel"/>.</remarks>
public sealed partial class GameOverlayView : UserControl
{
    /// <summary>Defines the <see cref="SafeArea"/> property.</summary>
    public static readonly StyledProperty<Thickness> SafeAreaProperty =
        AvaloniaProperty.Register<GameOverlayView, Thickness>(nameof(SafeArea));

    private GameOverlayViewModel? _model;

    /// <summary>Creates the overlay.</summary>
    public GameOverlayView()
    {
        InitializeComponent();
        Gamepad.StateChanged += OnGamepadChanged;
    }

    /// <summary>
    /// Gets or sets the safe area of the screen, which the on-screen gamepad keeps out of. The iOS head sets it.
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
        if (change.Property == SafeAreaProperty)
        {
            Gamepad.SafeArea = SafeArea;
        }
    }

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_model is not null)
        {
            _model.PropertyChanged -= OnModelChanged;
        }

        _model = DataContext as GameOverlayViewModel;
        if (_model is not null)
        {
            _model.PropertyChanged += OnModelChanged;
        }

        ShowLayout();
    }

    // The on-screen gamepad draws the layout that the title's entry names (docs/design/input.md
    // section 10). Setting the layout lets go of every touch, so it is set only when it changes.
    private void OnModelChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(GameOverlayViewModel.Layout))
        {
            ShowLayout();
        }
    }

    private void ShowLayout() => Gamepad.Layout = _model?.Layout ?? PadLayout.Standard;

    private void OnGamepadChanged(object? sender, EventArgs e) =>
        (DataContext as GameOverlayViewModel)?.UpdateGamepad(Gamepad.State);
}
