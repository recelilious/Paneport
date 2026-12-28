// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CoreFoundation;
using CoreGraphics;
using Foundation;
using Paneport.Core.Covers;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The covers of the sample titles, which the test app draws itself: a moon over hills in the colours of the title, and
// its name. They come through the app's own loader, but nothing is asked of the network, and no real cover ever stands
// in a picture (C-0007 section 4).
internal sealed class SampleCovers : ICoverSource
{
    private const int Width = 600;
    private const int Height = 900;

    // Two titles keep the plain cover: Steam names no file for the one, and has none for the other.
    private const uint WithoutAName = SampleTitles.FirstAppId + 4;
    private const uint WithoutAFile = SampleTitles.FirstAppId + 10;

    // For each title in turn: the sky from its top to the hills, the moon, the hills and the name. The cover of the one
    // that downloads is as bright as the bar on it.
    private static readonly (uint Top, uint Low, uint Moon, uint Hills, uint Name)[] s_colors =
    [
        (0x2B2A5E, 0xF08A5D, 0xFFD56B, 0x3A1F4D, 0xFFF3DC),
        (0x7A2E1D, 0xE9A15B, 0xFFE0A3, 0x4A1B12, 0xFFF0DD),
        (0xBFE6F5, 0xF5FBFF, 0xFFFFFF, 0x4C8FB0, 0x1D4E66),
        (0x0B1030, 0x3E4C9A, 0xF2F0D8, 0x060818, 0xE8EAFF),
        default,
        (0x29513A, 0xB7D08A, 0xF4F1C9, 0x17301F, 0xF2F7DF),
        (0xDDF3FA, 0xFFFFFF, 0xFFE9B0, 0xD3EBF5, 0x2F6E8A),
        (0x101522, 0x5C6C8F, 0xF6F3E4, 0x0A0D16, 0xE6EBF7),
        (0x3A2A1B, 0xC79A5B, 0xFBE8BE, 0x20160D, 0xFFF1D6),
        (0xF7B32B, 0xFCF6B1, 0xFFFFFF, 0xA9540B, 0x5A2C05),
        default,
        (0x1E6E8C, 0x8FD3E0, 0xFFFFFF, 0x0F3F52, 0xF0FBFF),
        (0x55372A, 0xD9A77A, 0xFFEBCF, 0x2C1A12, 0xFFF2E3),
    ];

    private static int s_open;

    private readonly Dictionary<uint, string> _names;

    private SampleCovers(IEnumerable<SteamTitle> titles) =>
        _names = titles.ToDictionary(title => title.AppId, title => title.Name);

    // Whether a cover that a page asked for is still to come.
    public static bool AreComing => Volatile.Read(ref s_open) > 0;

    // The name of a title's file, in one of the two shapes that Steam's have.
    public static string? FileOf(uint appId) => appId == WithoutAName ? null
        : appId % 2 == 0 ? "library_600x900_2x.jpg"
        : $"{new string('c', 40)}/library_600x900_2x.jpg";

    // Whether the title of a cover that has a name gets its own one.
    public static bool HasAFile(TitleCover cover) =>
        !cover.Key.StartsWith(WithoutAFile.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

    // A store over these covers, in the samples' own folder and with no game that could be in its way.
    public static CoverStore StoreFor(IEnumerable<SteamTitle> titles, string folder, ILog log)
    {
        var store = new CoverStore(folder, new SampleCovers(titles), () => true, TimeProvider.System, log);
        store.Emptied += static (_, _) => OwnCover.Forget();
        return store;
    }

    // UIKit draws on the main thread, and the store asks on another one.
    public async Task<byte[]?> LoadAsync(uint appId, string file, int limit, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref s_open);
        try
        {
            var drawn = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
            DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                try
                {
                    drawn.SetResult(appId == WithoutAFile ? null : Draw(appId));
                }
                catch (Exception exception)
                {
                    drawn.SetException(exception);
                }
            });
            return await drawn.Task.WaitAsync(cancellationToken);
        }
        finally
        {
            Interlocked.Decrement(ref s_open);
        }
    }

    private byte[] Draw(uint appId)
    {
        var place = (int)(appId - SampleTitles.FirstAppId);
        var colors = s_colors[place];
        using var format = new UIGraphicsImageRendererFormat { Scale = 1, Opaque = true };
        using var renderer = new UIGraphicsImageRenderer(new CGSize(Width, Height), format);
        using var picture = renderer.CreateImage(context =>
        {
            using var space = CGColorSpace.CreateSrgb()!;
            using var sky = new CGGradient(space, [Color(colors.Top).CGColor, Color(colors.Low).CGColor]);
            context.CGContext.DrawLinearGradient(
                sky, CGPoint.Empty, new CGPoint(0, Height), CGGradientDrawingOptions.None);

            var across = 190 + (place * 97 % 220);
            Color(colors.Moon).SetFill();
            UIBezierPath.FromOval(new CGRect(across - 95, 380, 190, 190)).Fill();

            Color(colors.Hills).ColorWithAlpha(0.55f).SetFill();
            Hill(640, 540, 700).Fill();
            Color(colors.Hills).SetFill();
            Hill(780, 830, 660).Fill();
            DrawName(_names[appId], Color(colors.Name));
        });
        using var bytes = picture.AsJPEG(0.85f)!;
        return bytes.ToArray();
    }

    // From one side to the other, up or down in the middle, and below that all of the picture.
    private static UIBezierPath Hill(int left, int middle, int right)
    {
        var path = new UIBezierPath();
        path.MoveTo(new CGPoint(0, left));
        path.AddCurveToPoint(
            new CGPoint(Width, right), new CGPoint(Width / 3, middle), new CGPoint(Width * 2 / 3, middle));
        path.AddLineTo(new CGPoint(Width, Height));
        path.AddLineTo(new CGPoint(0, Height));
        path.ClosePath();
        return path;
    }

    private static void DrawName(string name, UIColor color)
    {
        using var text = new NSString(name);
        var attributes = new UIStringAttributes
        {
            Font = UIFont.SystemFontOfSize(76, UIFontWeight.Heavy),
            ForegroundColor = color,
            ParagraphStyle = new NSMutableParagraphStyle { Alignment = UITextAlignment.Center },
        };
        text.WeakDrawString(new CGRect(40, 70, Width - 80, 300), attributes.Dictionary);
    }

    private static UIColor Color(uint rgb) =>
        UIColor.FromRGB((int)((rgb >> 16) & 0xFF), (int)((rgb >> 8) & 0xFF), (int)(rgb & 0xFF));
}
