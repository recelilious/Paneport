// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Paneport.DeviceTest;

// The status line over the running game (S5.0.1), built in code and free of iOS types. The root
// has no background, so a touch that hits none of its controls goes on to the game view
// (game-view-and-overlay.md section 6): the text and the plate behind it are not hit-testable, and
// only the button "End program" takes touches. The plate is a sibling behind the content, because
// in Avalonia a parent that cannot be hit takes its children out too. The line sits at the top, in
// the middle between the HUD at the left and the menu button at the right, inside the safe area
// that the head sets; its width is bounded, so that on a phone 402 points wide the text wraps in
// what the button leaves.
internal sealed class RunStatusView : Border
{
    // The widest the plate gets, so that it stays between the HUD and the menu button.
    private const double MaxPlateWidth = 340;

    private static readonly IBrush s_plate = new ImmutableSolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0));
    private static readonly IBrush s_text = new ImmutableSolidColorBrush(Color.FromRgb(240, 240, 240));

    private readonly RunStatusViewModel _viewModel;
    private readonly TextBlock _line;

    public RunStatusView(RunStatusViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        _viewModel = viewModel;
        _line = new TextBlock
        {
            Text = viewModel.Text,
            Foreground = s_text,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        Grid.SetColumn(_line, 0);
        var end = new Button
        {
            Content = "End program",
            Command = viewModel.EndProgramCommand,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        end.Classes.Add("end-program");
        Grid.SetColumn(end, 1);
        var content = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(8, 4),
            Children = { _line, end },
        };
        var plate = new Border
        {
            CornerRadius = new CornerRadius(4),
            Background = s_plate,
            IsHitTestVisible = false,
        };
        Child = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 4, 0, 0),
            MaxWidth = MaxPlateWidth,
            Children = { plate, content },
        };
        AttachedToVisualTree += (_, _) =>
        {
            _line.Text = _viewModel.Text;
            _viewModel.PropertyChanged += OnChanged;
        };
        DetachedFromVisualTree += (_, _) => _viewModel.PropertyChanged -= OnChanged;
    }

    // The safe area of the screen in points, from the head; the line stays inside it.
    public Thickness SafeArea
    {
        get => Padding;
        set => Padding = value;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RunStatusViewModel.Text))
        {
            _line.Text = _viewModel.Text;
        }
    }
}
