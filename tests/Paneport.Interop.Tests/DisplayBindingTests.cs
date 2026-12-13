// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using Xunit;

namespace Paneport.Interop.Tests;

// The display group of version 1.8 against the host test library: attach, resize and detach cross
// the interface on the stand-in main thread, and each refusal arrives as a HostException with its
// status and the host's message. The host never touches the layer, so a made-up address stands in
// for the CAMetalLayer; the CTest suite (tests/native/test_display.c) checks what a fork's handler
// hears, and the layout of pp_display_size_t is in the conformance test.
public sealed class DisplayBindingTests(HostFixture host)
{
    private const int WaitMilliseconds = 10000;

    private static readonly nint s_layer = 0x1000;
    private static readonly HostDisplaySize s_portrait = new(390, 844, 3, 120);
    private static readonly HostDisplaySize s_landscape = new(844, 390, 3, 60);

    [Fact]
    public void AttachResizeAndDetachCross()
    {
        host.Main.Run(() =>
        {
            HostDisplay.Attach(s_layer, s_portrait);
            try
            {
                HostDisplay.Resize(s_landscape);
            }
            finally
            {
                HostDisplay.Detach();
            }
        });
    }

    // Width, height, scale and rate differ, so a swapped member of the struct changes the line.
    [Fact]
    public void TheHostGetsEachValueOfTheSize()
    {
        const string Expected = "The display layer was attached: 1170x2532 pixels at scale 3.00, 120.0 Hz.";
        using var lines = new BlockingCollection<string>();
        host.Main.Run(() => NativeHost.SetLogHandler(line => lines.Add(line.Text)));
        try
        {
            host.Main.Run(() =>
            {
                HostDisplay.Attach(s_layer, s_portrait);
                HostDisplay.Detach();
            });

            // Lines of the other tests may come first.
            string? text;
            do
            {
                Assert.True(lines.TryTake(out text, WaitMilliseconds, TestContext.Current.CancellationToken));
            }
            while (text != Expected);
        }
        finally
        {
            host.Main.Run(() => NativeHost.SetLogHandler(null));
        }
    }

    [Fact]
    public void ALayerCanBeAttachedAgainAfterADetach()
    {
        host.Main.Run(() =>
        {
            HostDisplay.Attach(s_layer, s_portrait);
            HostDisplay.Detach();
            HostDisplay.Attach(s_layer + 0x10, s_landscape);
            HostDisplay.Detach();
        });
    }

    // The library holds no fork, so no driver ever registers.
    [Fact]
    public void NoDriverHasLoadedWithoutAFork()
    {
        var loaded = true;
        host.Main.Run(() => loaded = HostDisplay.DriverLoaded());
        Assert.False(loaded);
        var wrongThread = Assert.Throws<HostException>(() => HostDisplay.DriverLoaded());
        Assert.Equal(HostStatus.WrongThread, wrongThread.Status);
    }

    [Fact]
    public void ResizingOrDetachingWithoutALayerHasNoDisplay()
    {
        var resize = Assert.Throws<HostException>(() => host.Main.Run(() => HostDisplay.Resize(s_portrait)));
        Assert.Equal(HostStatus.NoDisplay, resize.Status);
        Assert.Contains("pp_display_resize", resize.Message, StringComparison.Ordinal);

        var detach = Assert.Throws<HostException>(() => host.Main.Run(HostDisplay.Detach));
        Assert.Equal(HostStatus.NoDisplay, detach.Status);
        Assert.Contains("pp_display_detach", detach.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ASecondAttachIsBusyAndKeepsTheFirstLayer()
    {
        host.Main.Run(() =>
        {
            HostDisplay.Attach(s_layer, s_portrait);
            try
            {
                var busy = Assert.Throws<HostException>(() => HostDisplay.Attach(s_layer + 0x10, s_landscape));
                Assert.Equal(HostStatus.Busy, busy.Status);
                HostDisplay.Resize(s_landscape);
            }
            finally
            {
                HostDisplay.Detach();
            }
        });
    }

    [Fact]
    public void ArgumentsOutsideTheLimitsAreRefused()
    {
        var sizes = new[]
        {
            new HostDisplaySize(double.NaN, 844, 3, 120),
            new HostDisplaySize(390, double.PositiveInfinity, 3, 120),
            new HostDisplaySize(390, 844, 0.49, 120),
            new HostDisplaySize(390, 844, 8.01, 120),
            new HostDisplaySize(390, 844, 3, 0.99),
            new HostDisplaySize(390, 844, 3, 1000.01),
            new HostDisplaySize(0.4, 844, 1, 60),
            new HostDisplaySize(16384.5, 844, 1, 60),
        };

        host.Main.Run(() =>
        {
            var noLayer = Assert.Throws<HostException>(() => HostDisplay.Attach(0, s_portrait));
            Assert.Equal(HostStatus.InvalidArgument, noLayer.Status);

            foreach (var size in sizes)
            {
                var refused = Assert.Throws<HostException>(() => HostDisplay.Attach(s_layer, size));
                Assert.Equal(HostStatus.InvalidArgument, refused.Status);
                Assert.Contains("pp_display_attach", refused.Message, StringComparison.Ordinal);
            }

            // Nothing was attached, so a good attach works and a bad resize is refused after it.
            HostDisplay.Attach(s_layer, s_portrait);
            try
            {
                var refused = Assert.Throws<HostException>(() => HostDisplay.Resize(sizes[0]));
                Assert.Equal(HostStatus.InvalidArgument, refused.Status);
            }
            finally
            {
                HostDisplay.Detach();
            }
        });
    }

    [Fact]
    public void AnotherThreadIsRefused()
    {
        var attach = Assert.Throws<HostException>(() => HostDisplay.Attach(s_layer, s_portrait));
        Assert.Equal(HostStatus.WrongThread, attach.Status);
        Assert.Contains("main thread", attach.Message, StringComparison.Ordinal);

        var resize = Assert.Throws<HostException>(() => HostDisplay.Resize(s_portrait));
        Assert.Equal(HostStatus.WrongThread, resize.Status);

        var detach = Assert.Throws<HostException>(HostDisplay.Detach);
        Assert.Equal(HostStatus.WrongThread, detach.Status);
    }
}
