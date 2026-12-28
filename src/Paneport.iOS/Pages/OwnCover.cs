// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using CoreGraphics;
using Foundation;
using ImageIO;
using Paneport.Core.Covers;
using UIKit;

namespace Paneport.IOS.Pages;

// The titles' own covers as pictures (library-and-downloads.md section 17). Each is read and brought to its size away
// from the main thread, and the last ones are kept for a while.
internal static class OwnCover
{
    // A file with more pixels along a side is no cover, and would take much memory to read.
    private const int LongestSide = 4096;

    // As with the plain covers, iOS empties the cache too when memory runs short.
    private static readonly NSCache s_kept = new() { TotalCostLimit = 24 * 1024 * 1024 };

    // The picture if it is kept.
    public static UIImage? Find(TitleCover cover, CoverSize size)
    {
        using var key = KeyOf(cover, size);
        return s_kept.ObjectForKey(key) as UIImage;
    }

    // Gives the picture, or null where there is none to show now. Called on the main thread, which it never holds up.
    public static async Task<UIImage?> LoadAsync(TitleCover cover, CoverSize size, CancellationToken cancellationToken)
    {
        if (await cover.OpenAsync(cancellationToken) is not { } path)
        {
            return null;
        }

        // It begins with the scale of the screen, at which the plain covers are drawn too.
        using var format = new UIGraphicsImageRendererFormat();
        var scale = format.Scale;
        CGImage? pixels = null;
        Exception? cause = null;
        try
        {
            pixels = await Task.Run(() => Read(path, size, scale), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            cause = exception;
        }

        if (pixels is null)
        {
            _ = cover.DiscardAsync(cause);
            return null;
        }

        using (pixels)
        {
            var picture = UIImage.FromImage(pixels, scale, UIImageOrientation.Up);
            using var key = KeyOf(cover, size);
            s_kept.SetCost(picture, key, (nuint)(pixels.BytesPerRow * pixels.Height));
            return picture;
        }
    }

    // After a sign-out, and when a game takes the screen. It may be called on any thread.
    public static void Forget() => s_kept.RemoveAllObjects();

    private static NSString KeyOf(TitleCover cover, CoverSize size) => new(string.Create(
        CultureInfo.InvariantCulture, $"{cover.Key} {size.Width} {size.Height} {size.Radius}"));

    // The cover fills the size, and what stands over is cut away at both sides alike.
    private static CGImage? Read(string path, CoverSize size, nfloat scale)
    {
        using var file = NSUrl.CreateFileUrl(path, false, null);
        using var source = CGImageSource.FromUrl(file);
        var found = source?.GetProperties(0);
        if (found?.PixelWidth is not (> 0 and <= LongestSide and var across)
            || found.PixelHeight is not (> 0 and <= LongestSide and var down))
        {
            return null;
        }

        var (width, height) = ((int)(size.Width * scale), (int)(size.Height * scale));
        var factor = Math.Max((double)width / across, (double)height / down);
        using var small = source!.CreateThumbnail(0, new CGImageThumbnailOptions
        {
            CreateThumbnailFromImageAlways = true,
            MaxPixelSize = (int)Math.Ceiling(Math.Max(across, down) * Math.Min(factor, 1)),
        });
        using var colors = CGColorSpace.CreateSrgb();
        if (small is null || colors is null)
        {
            return null;
        }

        // Without round corners nothing of it is transparent, and it is drawn faster.
        var isRound = size.Radius > 0;
        using var canvas = new CGBitmapContext(
            IntPtr.Zero, width, height, 8, 0, colors,
            isRound ? CGImageAlphaInfo.PremultipliedLast : CGImageAlphaInfo.NoneSkipLast);
        if (isRound)
        {
            using var shape = CGPath.FromRoundedRect(
                new CGRect(0, 0, width, height), size.Radius * scale, size.Radius * scale);
            canvas.AddPath(shape);
            canvas.Clip();
        }

        var (drawnAcross, drawnDown) = (across * factor, down * factor);
        canvas.InterpolationQuality = CGInterpolationQuality.High;
        canvas.DrawImage(
            new CGRect((width - drawnAcross) / 2, (height - drawnDown) / 2, drawnAcross, drawnDown), small);
        return canvas.ToImage();
    }
}
