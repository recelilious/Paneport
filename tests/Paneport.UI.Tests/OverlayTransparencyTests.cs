// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Embedding;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// docs/design/game-view-and-overlay.md section 5: the root of the overlay view is transparent, so
// that the game view shows through, and the shell keeps its opaque look through its own border.
public sealed class OverlayTransparencyTests
{
    [AvaloniaFact]
    public void TheStyleMakesTheRootAndItsFallbackTransparent()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var root = EmbeddedRoot.Show(new Border());

        Assert.Equal(Colors.Transparent, Assert.IsAssignableFrom<ISolidColorBrush>(root.Background).Color);
        Assert.Equal(Colors.Transparent, Assert.IsAssignableFrom<ISolidColorBrush>(root.TransparencyBackgroundFallback).Color);
        Assert.True(warnings.Entries.Count == 0, string.Join(Environment.NewLine, warnings.Entries));
    }

    [AvaloniaFact]
    public void TheShellStaysOpaqueThroughItsOwnBorder()
    {
        using var warnings = AvaloniaWarnings.Record();
        var shell = new Border { Child = new TextBlock { Text = "Shell" } };
        shell.Classes.Add("shell");
        using var root = EmbeddedRoot.Show(shell);

        var border = ShellBorder(root);
        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(border.Background);
        Assert.True(root.TryFindResource("SystemRegionBrush", root.ActualThemeVariant, out var theme));
        var expected = Assert.IsAssignableFrom<ISolidColorBrush>(theme);
        Assert.Equal(expected.Color, brush.Color);
        Assert.Equal(255, brush.Color.A);
        Assert.Equal(1, brush.Opacity);

        var corner = border.TranslatePoint(new Point(border.Bounds.Width, border.Bounds.Height), root);
        Assert.Equal(new Rect(0, 0, 1024, 768), new Rect(border.TranslatePoint(default, root)!.Value, border.Bounds.Size));
        Assert.Equal(new Point(1024, 768), corner);
        Assert.True(warnings.Entries.Count == 0, string.Join(Environment.NewLine, warnings.Entries));
    }

    internal static Border ShellBorder(EmbeddableControlRoot root) =>
        root.GetVisualDescendants().OfType<Border>().Single(border => border.Classes.Contains("shell"));
}
