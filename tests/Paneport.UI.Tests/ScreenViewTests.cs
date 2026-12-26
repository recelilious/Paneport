// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Paneport.UI.Input;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// docs/design/game-view-and-overlay.md section 2: the screen shows an overlay, or nothing.
public sealed class ScreenViewTests
{
    [AvaloniaFact]
    public void WithoutAnOverlayItIsEmptyAndTakesNoTouch()
    {
        var screen = new ScreenView();
        using var root = EmbeddedRoot.Show(screen);

        Assert.False(screen.IsOverlayShown);
        Assert.Null(screen.Overlay);
        Assert.Null(screen.Background);
        Assert.False(TouchPassThrough.Keeps(root, new Point(200, 150)));
    }

    [AvaloniaFact]
    public void ItShowsAnOverlayAndTakesItAway()
    {
        var screen = new ScreenView();
        using var root = EmbeddedRoot.Show(screen);
        var overlay = new Button { Content = "Overlay" };

        screen.Overlay = overlay;
        EmbeddedRoot.Settle(root);

        Assert.True(screen.IsOverlayShown);
        Assert.Same(overlay, screen.Overlay);
        Assert.True(overlay.IsEffectivelyVisible);
        Assert.Contains(screen, overlay.GetVisualAncestors());

        screen.Overlay = null;
        EmbeddedRoot.Settle(root);

        Assert.False(screen.IsOverlayShown);
        Assert.Null(overlay.Parent);
    }

    [AvaloniaFact]
    public void ReplacingTheOverlayKeepsOnlyTheNewOne()
    {
        var screen = new ScreenView();
        var first = new Button();
        var second = new Button();

        screen.Overlay = first;
        screen.Overlay = second;

        Assert.Null(first.Parent);
        Assert.Same(second, Assert.Single(screen.Children));
    }
}
