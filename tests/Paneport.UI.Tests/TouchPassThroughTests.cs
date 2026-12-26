// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Paneport.UI.Input;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// docs/design/game-view-and-overlay.md section 6: what the overlay keeps and what falls through
// to the game view, on a root of 1024 by 768 with the app's style.
public sealed class TouchPassThroughTests
{
    // An enabled button, a disabled one, a panel that cannot be hit with a red border in it, and
    // a blue border, each at a place of its own. Nothing else has a background.
    private static Grid Content(out Button enabled, out Button disabled)
    {
        enabled = new Button { Content = "On", Width = 200, Height = 100, Margin = new Thickness(100, 100, 0, 0) };
        disabled = new Button { Content = "Off", Width = 200, Height = 100, Margin = new Thickness(400, 100, 0, 0), IsEnabled = false };
        var grid = new Grid();
        grid.Children.Add(enabled);
        grid.Children.Add(disabled);
        grid.Children.Add(new Panel
        {
            IsHitTestVisible = false,
            Width = 100,
            Height = 100,
            Margin = new Thickness(700, 100, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Children = { new Border { Background = Brushes.Red } },
        });
        grid.Children.Add(new Border
        {
            Background = Brushes.Blue,
            Width = 100,
            Height = 100,
            Margin = new Thickness(100, 400, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        });
        foreach (var child in grid.Children.OfType<Button>())
        {
            child.HorizontalAlignment = HorizontalAlignment.Left;
            child.VerticalAlignment = VerticalAlignment.Top;
        }

        return grid;
    }

    [AvaloniaFact]
    public void ControlsAreKeptAndADisabledButtonToo()
    {
        using var root = EmbeddedRoot.Show(Content(out _, out _));

        Assert.True(TouchPassThrough.Keeps(root, new Point(200, 150)));
        Assert.True(TouchPassThrough.Keeps(root, new Point(500, 150)));
        Assert.True(TouchPassThrough.Keeps(root, new Point(150, 450)));
    }

    [AvaloniaFact]
    public void TheEdgesOfAControlAreKeptAndOnePixelBeyondThemPasses()
    {
        using var root = EmbeddedRoot.Show(Content(out _, out _));

        Assert.True(TouchPassThrough.Keeps(root, new Point(101, 150)));
        Assert.False(TouchPassThrough.Keeps(root, new Point(99, 150)));
        Assert.True(TouchPassThrough.Keeps(root, new Point(299, 150)));
        Assert.False(TouchPassThrough.Keeps(root, new Point(301, 150)));
        Assert.True(TouchPassThrough.Keeps(root, new Point(150, 101)));
        Assert.False(TouchPassThrough.Keeps(root, new Point(150, 99)));
        Assert.True(TouchPassThrough.Keeps(root, new Point(150, 199)));
        Assert.False(TouchPassThrough.Keeps(root, new Point(150, 201)));
    }

    [AvaloniaFact]
    public void GapsAPanelThatCannotBeHitAndPointsOutsideTheRootPass()
    {
        using var root = EmbeddedRoot.Show(Content(out _, out _));

        Assert.False(TouchPassThrough.Keeps(root, new Point(50, 50)));
        Assert.False(TouchPassThrough.Keeps(root, new Point(350, 150)));
        Assert.False(TouchPassThrough.Keeps(root, new Point(750, 150)));
        Assert.False(TouchPassThrough.Keeps(root, new Point(-5, 10)));
        Assert.False(TouchPassThrough.Keeps(root, new Point(1030, 10)));
        Assert.False(TouchPassThrough.Keeps(root, new Point(10, 800)));
    }

    [AvaloniaFact]
    public void TheOpaqueShellKeepsEveryPoint()
    {
        var shell = new Border { Child = Content(out _, out _) };
        shell.Classes.Add("shell");
        using var root = EmbeddedRoot.Show(shell);

        // From 1, because the compositor's hit test leaves out the top and left edge itself.
        var gaps = 0;
        for (var x = 1; x < 1024; x += 37)
        {
            for (var y = 1; y < 768; y += 37)
            {
                Assert.True(TouchPassThrough.Keeps(root, new Point(x, y)), $"({x}, {y})");
                gaps++;
            }
        }

        Assert.True(TouchPassThrough.Keeps(root, new Point(1023, 767)));
        Assert.True(gaps > 500);
    }

    [AvaloniaFact]
    public void AnOverlayOnlyKeepsItsControls()
    {
        var screen = new ScreenView();
        using var root = EmbeddedRoot.Show(screen);

        screen.Overlay = Content(out _, out _);
        EmbeddedRoot.Settle(root);

        Assert.False(TouchPassThrough.Keeps(root, new Point(50, 50)));
        Assert.True(TouchPassThrough.Keeps(root, new Point(200, 150)));
    }

    [AvaloniaFact]
    public void AnOpenPopupAndItsLightDismissLayerAreKept()
    {
        var target = new Button { Content = "Open", Width = 100, Height = 40, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(100, 100, 0, 0) };
        var content = new Border { Background = Brushes.Blue, Width = 200, Height = 100 };
        var popup = new Popup
        {
            PlacementTarget = target,
            Placement = PlacementMode.Bottom,
            IsLightDismissEnabled = true,
            Child = content,
        };
        var grid = new Grid();
        grid.Children.Add(target);
        grid.Children.Add(popup);
        using var root = EmbeddedRoot.Show(grid);
        Assert.False(TouchPassThrough.Keeps(root, new Point(600, 600)));

        popup.IsOpen = true;
        EmbeddedRoot.Settle(root);

        var middle = content.TranslatePoint(new Point(100, 50), root);
        Assert.NotNull(middle);
        Assert.True(TouchPassThrough.Keeps(root, middle.Value));
        Assert.True(TouchPassThrough.Keeps(root, new Point(600, 600)));
    }
}
