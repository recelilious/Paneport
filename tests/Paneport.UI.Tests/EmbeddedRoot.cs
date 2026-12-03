// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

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
    public static EmbeddableControlRoot Show(Control content)
    {
        var root = new EmbeddableControlRoot(PlatformManager.CreateWindow());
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
