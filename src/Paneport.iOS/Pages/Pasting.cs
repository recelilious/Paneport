// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using Foundation;
using UIKit;

namespace Paneport.IOS.Pages;

// iOS's own paste button over a game, and the text that such a button hands over.
internal static class Pasting
{
    // iOS shows this button itself, so that it asks nothing before the app gets what was copied. It works only while it
    // can be read, so its ground does not let the game through.
    public static UIPasteControl ButtonOverAGame(UIView target, UIPasteControlDisplayMode mode) =>
        new(new UIPasteControlConfiguration
        {
            DisplayMode = mode,
            CornerStyle = UIButtonConfigurationCornerStyle.Capsule,
            BaseBackgroundColor = UIColor.FromWhiteAlpha(0.28f, 1),
            BaseForegroundColor = UIColor.White,
        })
        {
            Target = target,
        };

    // What a view or a page takes from such a button.
    public static UIPasteConfiguration Texts() => new(typeof(NSString));

    // Gives the text on the main thread, or null where there is none.
    public static void Read(NSItemProvider[] providers, Action<string?> take)
    {
        if (providers.FirstOrDefault(one => one.CanLoadObject(typeof(NSString))) is not { } provider)
        {
            take(null);
            return;
        }

        provider.LoadObject<NSString>((text, _) =>
        {
            var pasted = text?.ToString();
            DispatchQueue.MainQueue.DispatchAsync(() => take(pasted));
        });
    }
}
