// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using UIKit;

namespace Paneport.NativePage;

// A, B, X and Y as four glass buttons in a diamond, in one glass container.
internal static class FaceButtons
{
    private const int Size = 56;

    public const int Side = 3 * Size;

    public static UIVisualEffectView Create()
    {
        var container = new UIVisualEffectView(new UIGlassContainerEffect { Spacing = 8 })
        {
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        container.ContentView.AddSubview(Button("Y", Size, 0));
        container.ContentView.AddSubview(Button("X", 0, Size));
        container.ContentView.AddSubview(Button("B", 2 * Size, Size));
        container.ContentView.AddSubview(Button("A", Size, 2 * Size));
        return container;
    }

    private static UIButton Button(string name, int x, int y)
    {
        var configuration = UIButtonConfiguration.ClearGlassButtonConfiguration;
        configuration.Title = name;
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Capsule;
        configuration.BaseForegroundColor = UIColor.White;
        var button = UIButton.GetButton(configuration, null);
        button.Frame = new CGRect(x, y, Size, Size);
        return button;
    }
}
