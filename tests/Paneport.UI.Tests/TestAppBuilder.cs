// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Headless;
using Paneport.UI;
using Paneport.UI.Tests;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

// AvaloniaWarnings installs a sink in Avalonia's global logger for the length of a test, so tests
// in this assembly must not run at the same time.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Paneport.UI.Tests;

// Every [AvaloniaFact] and [AvaloniaTheory] test runs inside the real Paneport application on the
// headless platform. The platform draws nothing by default, which is all that the tests need. When
// PANEPORT_RENDER_DIR names a folder, it draws with Skia instead, so that PageRenders can save the
// pages as pictures; the other tests then run on the drawing platform as well.
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>();
        return PageRenders.IsEnabled
            ? builder.UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            : builder.UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }
}
