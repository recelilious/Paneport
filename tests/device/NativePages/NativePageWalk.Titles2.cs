// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// On the test branch alone: which way to make a filled button leaves its title readable on the sheet's glass.
internal sealed partial class NativePageWalk
{
    public static async Task TryTheTitlesAsync(UIViewController sheet, Action<string> say)
    {
        var view = ((UINavigationController)sheet).TopViewController!.View!;
        var first = ButtonsIn(view).First();
        var stack = (UIStackView)first.Superview!;
        var isDark = view.TraitCollection.UserInterfaceStyle == UIUserInterfaceStyle.Dark;
        var plain = isDark ? UIColor.Black : UIColor.White;
        List<(string Way, UIButton Button)> tried = [("repaired", first)];
        foreach (var way in (string[])["system", "plain", "attributed", "glass", "tinted", "opposite"])
        {
            var button = UIButton.GetButton(ConfigurationOf(way, plain), null);
            if (way == "opposite")
            {
                button.OverrideUserInterfaceStyle = isDark ? UIUserInterfaceStyle.Light : UIUserInterfaceStyle.Dark;
            }

            stack.AddArrangedSubview(button);
            tried.Add((way, button));
        }

        view.SetNeedsLayout();
        view.LayoutIfNeeded();
        await Task.Delay(2000);
        foreach (var (way, button) in tried)
        {
            say($"seen: the title \"{way}\" has a contrast of {Math.Round(ContrastOf(button), 1)}");
        }
    }

    private static UIButtonConfiguration ConfigurationOf(string way, UIColor plain)
    {
        var configuration = way is "glass" or "tinted"
            ? UIButtonConfiguration.ProminentGlassButtonConfiguration
            : UIButtonConfiguration.FilledButtonConfiguration;
        configuration.CornerStyle = UIButtonConfigurationCornerStyle.Capsule;
        configuration.ButtonSize = UIButtonConfigurationSize.Large;
        if (way == "attributed")
        {
            configuration.AttributedTitle = new NSAttributedString(way, foregroundColor: plain);
        }
        else
        {
            configuration.Title = way;
        }

        if (way != "tinted")
        {
            configuration.BaseBackgroundColor = way == "opposite" ? UIColor.SystemBackground : UIColor.Label;
            configuration.BaseForegroundColor = way switch
            {
                "system" => UIColor.SystemBackground,
                "opposite" => UIColor.Label,
                _ => plain,
            };
        }

        return configuration;
    }

    private readonly HashSet<string> _faint = [];

    // Here a faint title is only said, so that a check that sees badly does not end the walk.
    private string? TitlesAreFaint(UIView view)
    {
        if (FaintTitle(view) is { } faint && _faint.Add(faint))
        {
            say($"seen: faint: {faint}");
        }

        return null;
    }
}
