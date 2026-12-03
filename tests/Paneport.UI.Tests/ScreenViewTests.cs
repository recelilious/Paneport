// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// docs/design/game-view-and-overlay.md section 2: the screen shows the shell or an overlay, and
// goes from one to the other and back.
public sealed class ScreenViewTests
{
    [AvaloniaFact]
    public void ItStartsInTheShellStateWithoutABackground()
    {
        var shell = new TextBlock { Text = "Shell" };
        var screen = new ScreenView(shell);

        Assert.False(screen.IsOverlayShown);
        Assert.Null(screen.Overlay);
        Assert.Null(screen.Background);
        Assert.Same(shell, Assert.Single(screen.Children.OfType<Border>()).Child);
    }

    [AvaloniaFact]
    public void TheSafeAreaPadsTheShellBorder()
    {
        using var root = EmbeddedRoot.Show(new ScreenView(new Border()) { SafeArea = new Thickness(10, 20, 30, 40) });

        Assert.Equal(new Thickness(10, 20, 30, 40), OverlayTransparencyTests.ShellBorder(root).Padding);
    }

    [AvaloniaFact]
    public void ItSwitchesToAnOverlayAndBack()
    {
        var shell = new TextBlock { Text = "Shell" };
        var screen = new ScreenView(shell);
        using var root = EmbeddedRoot.Show(screen);
        var border = OverlayTransparencyTests.ShellBorder(root);
        var overlay = new Button { Content = "Overlay" };

        screen.Overlay = overlay;
        EmbeddedRoot.Settle(root);

        Assert.True(screen.IsOverlayShown);
        Assert.Same(overlay, screen.Overlay);
        Assert.False(border.IsVisible);
        Assert.True(overlay.IsEffectivelyVisible);
        Assert.Contains(screen, overlay.GetVisualAncestors());

        screen.Overlay = null;
        EmbeddedRoot.Settle(root);

        Assert.False(screen.IsOverlayShown);
        Assert.True(border.IsVisible);
        Assert.True(shell.IsEffectivelyVisible);
        Assert.Null(overlay.Parent);
    }

    [AvaloniaFact]
    public void ReplacingTheOverlayKeepsOnlyTheNewOne()
    {
        var screen = new ScreenView(new Border());
        var first = new Button();
        var second = new Button();

        screen.Overlay = first;
        screen.Overlay = second;

        Assert.Null(first.Parent);
        Assert.Same(screen, second.Parent);
        Assert.Equal(2, screen.Children.Count);
    }
}
