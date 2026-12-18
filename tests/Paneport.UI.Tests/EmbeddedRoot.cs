// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Embedding;
using Avalonia.Controls.Platform;
using Avalonia.Headless;
using Avalonia.Threading;

namespace Paneport.UI.Tests;

// Makes the root that the iOS head's overlay view has, an EmbeddableControlRoot, on the headless
// platform. Its constructor without a platform implementation throws, so the root takes the
// headless window's implementation.
internal static class EmbeddedRoot
{
    public static EmbeddableControlRoot Show(Control content) => Show(content, null);

    // A size gives the root a client area of that size in place of the headless window's default.
    public static EmbeddableControlRoot Show(Control content, Size? size)
    {
        var window = PlatformManager.CreateWindow();
        if (size is { } clientSize)
        {
            // The method is not public; the window implementation reads its size from here.
            var resize = window.GetType()
                .GetMethod("Resize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, [typeof(Size), typeof(WindowResizeReason)])
                ?? throw new InvalidOperationException("The headless window implementation has no Resize(Size, WindowResizeReason) any more.");
            resize.Invoke(window, [clientSize, WindowResizeReason.Unspecified]);
        }

        var root = new EmbeddableControlRoot(window);
        root.Prepare();
        root.StartRendering();
        root.Content = content;
        Settle(root);
        return root;
    }

    // Hit testing reads the compositor's tree, which follows the visual tree only after a render
    // tick, so a test that changed the tree settles before it asks where a touch goes.
    public static void Settle(EmbeddableControlRoot root)
    {
        Dispatcher.UIThread.RunJobs();
        root.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }
}
