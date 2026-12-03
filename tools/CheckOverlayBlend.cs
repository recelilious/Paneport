#!/usr/bin/env dotnet
// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Checks a screenshot of the overlay gate page (S2.1, L2 step 5) against the probe board of
// tools/Shared/OverlayBoard.cs: that the overlay's semi-transparent and rounded panels blend with
// the game view as docs/design/game-view-and-overlay.md section 9 expects, with no veil, tint or
// fringe. It reads a PNG with the .NET libraries alone (8 and 16 bit, color types 2 and 6, not
// interlaced, all filters, every CRC checked, size limits), reads the color space (cICP, then
// iCCP, then sRGB; sRGB and Display P3 only; HDR or any other space is not judged), finds the
// four finder markers, derives the board's position and scale (also when the screenshot is turned
// by 90 degrees), and compares every pixel of every region with the expected color converted to
// the screenshot's space. The tolerance is 6 levels of 255 per channel. A pixel within one pixel
// of a panel's edge may hold any value between the patch and the blend.
//
//   dotnet run tools/CheckOverlayBlend.cs -- <screenshot.png>   check a screenshot
//   dotnet run tools/CheckOverlayBlend.cs -- --self-test        check every rule on generated PNGs
//
// It prints PASS or FAIL and the worst difference for each region and a last line with the
// verdict, and never the path of the file. Exit codes: 0 every region passes, 1 a region fails,
// 2 usage, or a file that cannot be judged (not a PNG, damaged, resized, a marker missing, HDR or
// another color space). The color formulas are the public ones of IEC 61966-2-1 (sRGB), the
// chromaticities of Display P3, the Bradford adaptation and the ICC specification.

#:include Shared/OverlayBoard.cs
#:property PublishAot=false

using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;

try
{
    return args switch
    {
        ["--self-test"] => SelfTest.Run(),
        [var path] when !path.StartsWith("--", StringComparison.Ordinal) => Cli.Check(path),
        _ => Cli.Usage(),
    };
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
{
    // The message of these exceptions names the file, which the tool never prints.
    Console.Error.WriteLine("error: the file cannot be read");
    return 2;
}

internal static class Cli
{
    private const long MaxFileBytes = 128L * 1024 * 1024;

    public static int Usage()
    {
        Console.Error.WriteLine("usage: dotnet run tools/CheckOverlayBlend.cs -- <screenshot.png> | --self-test");
        return 2;
    }

    public static int Check(string path)
    {
        if (new FileInfo(path).Length > MaxFileBytes)
        {
            Console.Out.WriteLine("error: the file is too large to be a screenshot");
            Console.Out.WriteLine("verdict: cannot judge");
            return 2;
        }

        CheckResult result = BlendCheck.Analyze(File.ReadAllBytes(path));
        foreach (string line in result.Lines)
        {
            Console.Out.WriteLine(line);
        }

        return result.Exit;
    }
}

internal enum Space
{
    Srgb,
    DisplayP3,
}

internal sealed record ColorInfo(Space Space, string Source, string? Notice);

internal sealed record RegionResult(string Name, double Worst, int Bad);

internal sealed record CheckResult(int Exit, IReadOnlyList<string> Lines, IReadOnlyList<RegionResult> Regions);

// Color formulas, written from the public definitions.
internal static class ColorMath
{
    private static readonly double[] s_srgbPrimaries = [0.640, 0.330, 0.300, 0.600, 0.150, 0.060];
    private static readonly double[] s_p3Primaries = [0.680, 0.320, 0.265, 0.690, 0.150, 0.060];
    private static readonly double[] s_toP3 = Mul(Inv(RgbToXyz(s_p3Primaries)), RgbToXyz(s_srgbPrimaries));

    public static double ToLinear(double encoded255)
    {
        double v = encoded255 / 255.0;
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }

    public static double FromLinear(double linear)
    {
        double l = Math.Clamp(linear, 0.0, 1.0);
        double v = l <= 0.0031308 ? 12.92 * l : (1.055 * Math.Pow(l, 1.0 / 2.4)) - 0.055;
        return v * 255.0;
    }

    // An sRGB-encoded color (levels of 255) in the encoding of another space.
    public static (double R, double G, double B) FromSrgb(Space space, double r, double g, double b)
    {
        if (space == Space.Srgb)
        {
            return (r, g, b);
        }

        double lr = ToLinear(r);
        double lg = ToLinear(g);
        double lb = ToLinear(b);
        double[] m = s_toP3;
        return (
            FromLinear((m[0] * lr) + (m[1] * lg) + (m[2] * lb)),
            FromLinear((m[3] * lr) + (m[4] * lg) + (m[5] * lb)),
            FromLinear((m[6] * lr) + (m[7] * lg) + (m[8] * lb)));
    }

    // The colorants of a profile in the profile connection space (D50), as an ICC matrix profile
    // of the space holds them: the primaries' matrix adapted from D65 with Bradford's method.
    public static double[] Colorants(Space space)
    {
        double[] bradford = [0.8951, 0.2664, -0.1614, -0.7502, 1.7135, 0.0367, 0.0389, -0.0685, 1.0296];
        double[] d65 = [0.95047, 1.0, 1.08883];
        double[] d50 = [0.96422, 1.0, 0.82521];
        double[] cone65 = Apply(bradford, d65);
        double[] cone50 = Apply(bradford, d50);
        double[] scale = [cone50[0] / cone65[0], 0, 0, 0, cone50[1] / cone65[1], 0, 0, 0, cone50[2] / cone65[2]];
        double[] adapt = Mul(Inv(bradford), Mul(scale, bradford));
        return Mul(adapt, RgbToXyz(space == Space.Srgb ? s_srgbPrimaries : s_p3Primaries));
    }

    private static double[] RgbToXyz(double[] xy)
    {
        double[] p = new double[9];
        for (int i = 0; i < 3; i++)
        {
            double x = xy[2 * i];
            double y = xy[(2 * i) + 1];
            p[i] = x / y;
            p[3 + i] = 1.0;
            p[6 + i] = (1.0 - x - y) / y;
        }

        double[] white = [0.3127 / 0.3290, 1.0, (1.0 - 0.3127 - 0.3290) / 0.3290];
        double[] s = Apply(Inv(p), white);
        double[] m = new double[9];
        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 3; c++)
            {
                m[(r * 3) + c] = p[(r * 3) + c] * s[c];
            }
        }

        return m;
    }

    private static double[] Apply(double[] m, double[] v) =>
    [
        (m[0] * v[0]) + (m[1] * v[1]) + (m[2] * v[2]),
        (m[3] * v[0]) + (m[4] * v[1]) + (m[5] * v[2]),
        (m[6] * v[0]) + (m[7] * v[1]) + (m[8] * v[2]),
    ];

    private static double[] Mul(double[] a, double[] b)
    {
        double[] m = new double[9];
        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 3; c++)
            {
                m[(r * 3) + c] = (a[r * 3] * b[c]) + (a[(r * 3) + 1] * b[3 + c]) + (a[(r * 3) + 2] * b[6 + c]);
            }
        }

        return m;
    }

    private static double[] Inv(double[] m)
    {
        double c00 = (m[4] * m[8]) - (m[5] * m[7]);
        double c01 = (m[5] * m[6]) - (m[3] * m[8]);
        double c02 = (m[3] * m[7]) - (m[4] * m[6]);
        double det = (m[0] * c00) + (m[1] * c01) + (m[2] * c02);
        return
        [
            c00 / det,
            ((m[2] * m[7]) - (m[1] * m[8])) / det,
            ((m[1] * m[5]) - (m[2] * m[4])) / det,
            c01 / det,
            ((m[0] * m[8]) - (m[2] * m[6])) / det,
            ((m[2] * m[3]) - (m[0] * m[5])) / det,
            c02 / det,
            ((m[1] * m[6]) - (m[0] * m[7])) / det,
            ((m[0] * m[4]) - (m[1] * m[3])) / det,
        ];
    }
}

// Signed distance to a rounded rectangle, negative inside, in the unit of its arguments.
internal static class Shape
{
    public static double SignedDistance(double px, double py, double left, double top, double width, double height, double radius)
    {
        double hx = width / 2.0;
        double hy = height / 2.0;
        double qx = Math.Abs(px - (left + hx)) - (hx - radius);
        double qy = Math.Abs(py - (top + hy)) - (hy - radius);
        double outside = Math.Sqrt((Math.Max(qx, 0.0) * Math.Max(qx, 0.0)) + (Math.Max(qy, 0.0) * Math.Max(qy, 0.0)));
        return outside + Math.Min(Math.Max(qx, qy), 0.0) - radius;
    }
}

internal static class Crc32
{
    private static readonly uint[] s_table = Build();

    public static uint Compute(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            crc = s_table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return ~crc;
    }

    private static uint[] Build()
    {
        uint[] table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}

internal sealed class PngImage
{
    public required int Width { get; init; }

    public required int Height { get; init; }

    public required int BitDepth { get; init; }

    public required int BytesPerPixel { get; init; }

    public required long Stride { get; init; }

    // Rows of Stride + 1 bytes, unfiltered in place; the first byte of a row is left alone.
    public required byte[] Raw { get; init; }

    public byte[]? Cicp { get; set; }

    public byte[]? Iccp { get; set; }

    public bool HasSrgb { get; set; }

    public void GetRgb(int x, int y, out double r, out double g, out double b)
    {
        long o = (y * (Stride + 1)) + 1 + ((long)x * BytesPerPixel);
        if (BitDepth == 8)
        {
            r = Raw[o];
            g = Raw[o + 1];
            b = Raw[o + 2];
        }
        else
        {
            r = ((Raw[o] << 8) | Raw[o + 1]) / 257.0;
            g = ((Raw[o + 2] << 8) | Raw[o + 3]) / 257.0;
            b = ((Raw[o + 4] << 8) | Raw[o + 5]) / 257.0;
        }
    }
}

internal static class PngReader
{
    private const int MaxDimension = 16384;
    private const long MaxPixels = 16L * 1024 * 1024;

    public static PngImage Read(byte[] file)
    {
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (file.Length < 8 || !file.AsSpan(0, 8).SequenceEqual(signature))
        {
            throw new InvalidDataException("the file is not a PNG (only PNG is accepted, since other formats lose pixels)");
        }

        int pos = 8;
        bool first = true;
        bool end = false;
        int width = 0;
        int height = 0;
        int depth = 0;
        int colorType = 0;
        byte[]? cicp = null;
        byte[]? iccp = null;
        bool srgb = false;
        using MemoryStream idat = new();
        while (pos < file.Length && !end)
        {
            if (file.Length - pos < 12)
            {
                throw new InvalidDataException("the file is truncated");
            }

            uint length = BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(pos));
            if (length > int.MaxValue || pos + 12L + length > file.Length)
            {
                throw new InvalidDataException("the file is truncated");
            }

            int len = (int)length;
            string type = Encoding.ASCII.GetString(file, pos + 4, 4);
            foreach (char c in type)
            {
                if (!char.IsAsciiLetter(c))
                {
                    throw new InvalidDataException("a chunk has an invalid type");
                }
            }

            uint stored = BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(pos + 8 + len));
            if (Crc32.Compute(file.AsSpan(pos + 4, 4 + len)) != stored)
            {
                throw new InvalidDataException("a " + type + " chunk fails its CRC");
            }

            ReadOnlySpan<byte> body = file.AsSpan(pos + 8, len);
            if (first != (type == "IHDR"))
            {
                throw new InvalidDataException("the first chunk is not IHDR, or IHDR is repeated");
            }

            switch (type)
            {
                case "IHDR":
                    if (len != 13)
                    {
                        throw new InvalidDataException("IHDR has the wrong size");
                    }

                    uint w = BinaryPrimitives.ReadUInt32BigEndian(body);
                    uint h = BinaryPrimitives.ReadUInt32BigEndian(body[4..]);
                    if (w == 0 || h == 0 || w > MaxDimension || h > MaxDimension || (long)w * h > MaxPixels)
                    {
                        throw new InvalidDataException("the image is empty or larger than a screenshot can be");
                    }

                    width = (int)w;
                    height = (int)h;
                    depth = body[8];
                    colorType = body[9];
                    if (depth is not (8 or 16) || colorType is not (2 or 6))
                    {
                        throw new InvalidDataException("only 8 and 16 bit RGB and RGBA are accepted");
                    }

                    if (body[10] != 0 || body[11] != 0)
                    {
                        throw new InvalidDataException("unknown compression or filter method");
                    }

                    if (body[12] != 0)
                    {
                        throw new InvalidDataException("interlaced PNG is not accepted");
                    }

                    first = false;
                    break;
                case "cICP":
                    cicp = body.ToArray();
                    break;
                case "iCCP":
                    iccp = body.ToArray();
                    break;
                case "sRGB":
                    srgb = true;
                    break;
                case "IDAT":
                    idat.Write(body);
                    break;
                case "IEND":
                    end = true;
                    break;
                default:
                    if ((type[0] & 0x20) == 0 && type != "PLTE")
                    {
                        throw new InvalidDataException("an unknown critical chunk");
                    }

                    break;
            }

            pos += 12 + len;
        }

        if (first || !end || idat.Length == 0)
        {
            throw new InvalidDataException("the file is truncated");
        }

        int channels = colorType == 2 ? 3 : 4;
        int bpp = channels * depth / 8;
        long stride = (long)width * bpp;
        byte[] raw = new byte[height * (stride + 1)];
        try
        {
            using ZLibStream z = new(new MemoryStream(idat.GetBuffer(), 0, (int)idat.Length), CompressionMode.Decompress);
            z.ReadExactly(raw);
            if (z.ReadByte() >= 0)
            {
                throw new InvalidDataException("the image data is longer than the header says");
            }
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException("the image data is truncated");
        }

        Unfilter(raw, height, (int)stride, bpp);
        return new PngImage
        {
            Width = width,
            Height = height,
            BitDepth = depth,
            BytesPerPixel = bpp,
            Stride = stride,
            Raw = raw,
            Cicp = cicp,
            Iccp = iccp,
            HasSrgb = srgb,
        };
    }

    private static void Unfilter(byte[] raw, int height, int stride, int bpp)
    {
        for (int y = 0; y < height; y++)
        {
            int row = y * (stride + 1);
            int filter = raw[row];
            int cur = row + 1;
            int prev = cur - (stride + 1);
            for (int i = 0; i < stride; i++)
            {
                int a = i >= bpp ? raw[cur + i - bpp] : 0;
                int b = y > 0 ? raw[prev + i] : 0;
                int c = i >= bpp && y > 0 ? raw[prev + i - bpp] : 0;
                int predictor;
                switch (filter)
                {
                    case 0:
                        predictor = 0;
                        break;
                    case 1:
                        predictor = a;
                        break;
                    case 2:
                        predictor = b;
                        break;
                    case 3:
                        predictor = (a + b) / 2;
                        break;
                    case 4:
                        int p = a + b - c;
                        int pa = Math.Abs(p - a);
                        int pb = Math.Abs(p - b);
                        int pc = Math.Abs(p - c);
                        predictor = pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
                        break;
                    default:
                        throw new InvalidDataException("an unknown row filter");
                }

                raw[cur + i] = (byte)(raw[cur + i] + predictor);
            }
        }
    }
}

internal static class ColorSpaces
{
    private const int MaxProfileBytes = 4 * 1024 * 1024;

    public static string Name(Space space) => space == Space.Srgb ? "sRGB" : "Display P3";

    public static ColorInfo Detect(PngImage image)
    {
        if (image.Cicp is { } cicp)
        {
            if (cicp.Length != 4)
            {
                throw new InvalidDataException("the cICP chunk has the wrong size");
            }

            int primaries = cicp[0];
            int transfer = cicp[1];
            if (transfer is 16 or 18)
            {
                throw new InvalidDataException("the screenshot is HDR (cICP transfer " + (transfer == 16 ? "PQ" : "HLG") + "); the gate needs the SDR screenshot format");
            }

            if (cicp[2] != 0 || cicp[3] != 1)
            {
                throw new InvalidDataException("cICP does not describe full-range RGB");
            }

            return (primaries, transfer) switch
            {
                (1, 13) => new ColorInfo(Space.Srgb, "cICP", null),
                (12, 13) => new ColorInfo(Space.DisplayP3, "cICP", null),
                _ => throw new InvalidDataException("the cICP color space is neither sRGB nor Display P3"),
            };
        }

        if (image.Iccp is { } iccp)
        {
            return new ColorInfo(FromProfile(Decompress(iccp)), "iCCP", null);
        }

        if (image.HasSrgb)
        {
            return new ColorInfo(Space.Srgb, "sRGB chunk", null);
        }

        return new ColorInfo(Space.Srgb, "none", "the file names no color space and is counted as sRGB");
    }

    private static byte[] Decompress(byte[] chunk)
    {
        int zero = Array.IndexOf(chunk, (byte)0);
        if (zero < 1 || zero > 79 || chunk.Length < zero + 3 || chunk[zero + 1] != 0)
        {
            throw new InvalidDataException("the iCCP chunk is not valid");
        }

        using MemoryStream output = new();
        using ZLibStream z = new(new MemoryStream(chunk, zero + 2, chunk.Length - zero - 2), CompressionMode.Decompress);
        byte[] buffer = new byte[8192];
        int n;
        while ((n = z.Read(buffer)) > 0)
        {
            output.Write(buffer, 0, n);
            if (output.Length > MaxProfileBytes)
            {
                throw new InvalidDataException("the embedded profile is too large");
            }
        }

        return output.ToArray();
    }

    private static Space FromProfile(byte[] p)
    {
        if (p.Length < 132 || Encoding.ASCII.GetString(p, 36, 4) != "acsp")
        {
            throw new InvalidDataException("the embedded profile is not valid");
        }

        if (Encoding.ASCII.GetString(p, 16, 4) != "RGB ")
        {
            throw new InvalidDataException("the embedded profile is not an RGB profile");
        }

        uint count = BinaryPrimitives.ReadUInt32BigEndian(p.AsSpan(128));
        if (count > 200 || 132 + (12L * count) > p.Length)
        {
            throw new InvalidDataException("the embedded profile has a damaged tag table");
        }

        Dictionary<string, (int Offset, int Size)> tags = [];
        for (int i = 0; i < count; i++)
        {
            int entry = 132 + (12 * i);
            uint offset = BinaryPrimitives.ReadUInt32BigEndian(p.AsSpan(entry + 4));
            uint size = BinaryPrimitives.ReadUInt32BigEndian(p.AsSpan(entry + 8));
            if (offset > p.Length || size > p.Length - offset)
            {
                throw new InvalidDataException("the embedded profile has a tag outside the profile");
            }

            tags[Encoding.ASCII.GetString(p, entry, 4)] = ((int)offset, (int)size);
        }

        string[] needed = ["rXYZ", "gXYZ", "bXYZ", "rTRC", "gTRC", "bTRC"];
        foreach (string tag in needed)
        {
            if (!tags.ContainsKey(tag))
            {
                throw new InvalidDataException("the embedded profile is not a matrix and curves profile, so its space cannot be told");
            }
        }

        double[] colorants = new double[9];
        string[] xyz = ["rXYZ", "gXYZ", "bXYZ"];
        for (int c = 0; c < 3; c++)
        {
            (int offset, int size) = tags[xyz[c]];
            if (size < 20 || Encoding.ASCII.GetString(p, offset, 4) != "XYZ ")
            {
                throw new InvalidDataException("the embedded profile has a damaged colorant");
            }

            for (int k = 0; k < 3; k++)
            {
                colorants[(3 * c) + k] = BinaryPrimitives.ReadInt32BigEndian(p.AsSpan(offset + 8 + (4 * k))) / 65536.0;
            }
        }

        Space? found = null;
        foreach (Space candidate in new[] { Space.Srgb, Space.DisplayP3 })
        {
            double[] expected = ColorMath.Colorants(candidate);
            bool match = true;
            for (int c = 0; c < 3; c++)
            {
                for (int k = 0; k < 3; k++)
                {
                    // The matrix of the colorants has the colorants as columns.
                    match &= Math.Abs(colorants[(3 * c) + k] - expected[(3 * k) + c]) <= 0.01;
                }
            }

            if (match)
            {
                found = candidate;
            }
        }

        if (found is null)
        {
            throw new InvalidDataException("the embedded profile's primaries are neither sRGB's nor Display P3's");
        }

        foreach (string tag in new[] { "rTRC", "gTRC", "bTRC" })
        {
            (int offset, int size) = tags[tag];
            for (int i = 0; i <= 16; i++)
            {
                double x = i / 16.0;
                if (Math.Abs(EvalCurve(p, offset, size, x) - ColorMath.ToLinear(x * 255.0)) > 0.01)
                {
                    throw new InvalidDataException("the embedded profile's transfer curve is not sRGB's (an HDR profile?)");
                }
            }
        }

        return found.Value;
    }

    private static double EvalCurve(byte[] p, int off, int size, double x)
    {
        if (size < 12)
        {
            throw new InvalidDataException("the embedded profile has a damaged curve");
        }

        string kind = Encoding.ASCII.GetString(p, off, 4);
        if (kind == "curv")
        {
            uint n = BinaryPrimitives.ReadUInt32BigEndian(p.AsSpan(off + 8));
            if (n == 0)
            {
                return x;
            }

            if (n == 1)
            {
                return Math.Pow(x, BinaryPrimitives.ReadUInt16BigEndian(p.AsSpan(off + 12)) / 256.0);
            }

            if (n > 65536 || 12 + (2L * n) > size)
            {
                throw new InvalidDataException("the embedded profile has a damaged curve");
            }

            double at = x * (n - 1);
            int i = (int)Math.Floor(at);
            int j = (int)Math.Min(i + 1, n - 1);
            double lo = BinaryPrimitives.ReadUInt16BigEndian(p.AsSpan(off + 12 + (2 * i))) / 65535.0;
            double hi = BinaryPrimitives.ReadUInt16BigEndian(p.AsSpan(off + 12 + (2 * j))) / 65535.0;
            return lo + ((hi - lo) * (at - i));
        }

        if (kind == "para")
        {
            int type = BinaryPrimitives.ReadUInt16BigEndian(p.AsSpan(off + 8));
            int[] counts = [1, 3, 4, 5, 7];
            if (type >= counts.Length || 12 + (4 * counts[type]) > size)
            {
                throw new InvalidDataException("the embedded profile has a damaged curve");
            }

            double[] v = new double[7];
            for (int i = 0; i < counts[type]; i++)
            {
                v[i] = BinaryPrimitives.ReadInt32BigEndian(p.AsSpan(off + 12 + (4 * i))) / 65536.0;
            }

            double g = v[0];
            double a = v[1];
            double b = v[2];
            double c = v[3];
            double d = v[4];
            double e = v[5];
            double f = v[6];
            double lin = (a * x) + b;
            return type switch
            {
                0 => Math.Pow(x, g),
                1 => x >= -b / a ? Math.Pow(lin, g) : 0.0,
                2 => x >= -b / a ? Math.Pow(lin, g) + c : c,
                3 => x >= d ? Math.Pow(lin, g) : c * x,
                _ => x >= d ? Math.Pow(lin, g) + e : (c * x) + f,
            };
        }

        throw new InvalidDataException("the embedded profile has a curve of an unknown kind");
    }
}

internal readonly record struct FoundMarker(int X, int Y, int Width, int Height);

internal sealed record BoardLayout(int Scale, int OriginX, int OriginY, bool Upright);

// Finds the finder markers as the 1:1:3:1:1 run pattern along a row and along a column.
internal static class MarkerFinder
{
    private const int MaxMarkers = 64;
    private const int MaxProbes = 50000;

    private readonly record struct Run(int Start, int Length, bool Dark);

    public static bool[] DarkMap(PngImage image)
    {
        bool[] dark = new bool[image.Width * image.Height];
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                image.GetRgb(x, y, out double r, out double g, out double b);
                dark[(y * image.Width) + x] = (0.2126 * r) + (0.7152 * g) + (0.0722 * b) < 128.0;
            }
        }

        return dark;
    }

    public static List<FoundMarker> Find(bool[] dark, int width, int height)
    {
        List<FoundMarker> found = [];
        List<Run> runs = [];
        List<Run> column = [];
        int probes = 0;
        for (int y = 0; y < height; y++)
        {
            Runs(dark, y * width, 1, width, runs);
            for (int i = 0; i + 4 < runs.Count; i++)
            {
                if (!runs[i].Dark || !Plausible(runs, i, out double unit, out int total))
                {
                    continue;
                }

                int x0 = runs[i].Start;
                int row = y;
                if (found.Exists(m => Math.Abs(m.X - x0) <= 2 && row >= m.Y && row < m.Y + m.Height))
                {
                    continue;
                }

                if (++probes > MaxProbes)
                {
                    throw new InvalidDataException("too many shapes that look like markers");
                }

                Runs(dark, x0 + (total / 2), width, height, column);
                for (int k = 0; k + 4 < column.Count; k++)
                {
                    if (column[k].Dark
                        && Plausible(column, k, out double unitV, out int totalV)
                        && column[k].Start <= y
                        && y < column[k].Start + totalV
                        && Math.Abs(unitV - unit) <= Math.Max(1.0, 0.35 * unit))
                    {
                        found.Add(new FoundMarker(x0, column[k].Start, total, totalV));
                        break;
                    }
                }

                if (found.Count > MaxMarkers)
                {
                    throw new InvalidDataException("too many shapes that look like markers");
                }
            }
        }

        return found;
    }

    // The board's position and scale from four markers that stand at the corners of its rectangle.
    public static BoardLayout FindLayout(List<FoundMarker> markers)
    {
        if (markers.Count < 4)
        {
            throw new InvalidDataException("fewer than four finder markers were found");
        }

        bool approximate = false;
        foreach (FoundMarker p in markers)
        {
            foreach (FoundMarker q in markers)
            {
                if (q.X - p.X <= 0 || Math.Abs(q.Y - p.Y) > 3)
                {
                    continue;
                }

                foreach (FoundMarker r in markers)
                {
                    if (r.Y - p.Y <= 0 || Math.Abs(r.X - p.X) > 3)
                    {
                        continue;
                    }

                    foreach (FoundMarker s in markers)
                    {
                        if (Math.Abs(s.X - q.X) > 3 || Math.Abs(s.Y - r.Y) > 3)
                        {
                            continue;
                        }

                        int dh = q.X - p.X;
                        int dv = r.Y - p.Y;
                        bool upright = dh > dv;
                        double expected = upright ? 55.0 / 31.0 : 31.0 / 55.0;
                        if (Math.Abs(((double)dh / dv / expected) - 1.0) > 0.05)
                        {
                            continue;
                        }

                        approximate = true;
                        int u = p.Width / 7;
                        int dhExact = (upright ? OverlayBoard.Columns - 9 : OverlayBoard.Rows - 9) * u;
                        int dvExact = (upright ? OverlayBoard.Rows - 9 : OverlayBoard.Columns - 9) * u;
                        bool exact = u >= 2
                            && q.Y == p.Y && r.X == p.X && s.X == q.X && s.Y == r.Y
                            && dh == dhExact && dv == dvExact;
                        foreach (FoundMarker m in new[] { p, q, r, s })
                        {
                            exact &= m.Width == 7 * u && m.Height == 7 * u;
                        }

                        if (exact)
                        {
                            return new BoardLayout(u, p.X - u, p.Y - u, upright);
                        }
                    }
                }
            }
        }

        throw new InvalidDataException(approximate
            ? "the markers are not a whole number of pixels per module apart (the screenshot was resized or scaled)"
            : "the finder markers do not stand at the corners of the board's rectangle");
    }

    private static void Runs(bool[] dark, int start, int step, int count, List<Run> runs)
    {
        runs.Clear();
        int begin = 0;
        bool current = dark[start];
        for (int i = 1; i < count; i++)
        {
            bool value = dark[start + (i * step)];
            if (value != current)
            {
                runs.Add(new Run(begin, i - begin, current));
                begin = i;
                current = value;
            }
        }

        runs.Add(new Run(begin, count - begin, current));
    }

    private static bool Plausible(List<Run> runs, int i, out double unit, out int total)
    {
        total = 0;
        for (int k = 0; k < 5; k++)
        {
            total += runs[i + k].Length;
        }

        unit = total / 7.0;
        if (unit < 2.0)
        {
            return false;
        }

        double tol = Math.Max(1.0, 0.35 * unit);
        return Math.Abs(runs[i].Length - unit) <= tol
            && Math.Abs(runs[i + 1].Length - unit) <= tol
            && Math.Abs(runs[i + 2].Length - (3.0 * unit)) <= 2.0 * tol
            && Math.Abs(runs[i + 3].Length - unit) <= tol
            && Math.Abs(runs[i + 4].Length - unit) <= tol;
    }
}

internal static class BlendCheck
{
    public const double Tolerance = 6.0;

    public static CheckResult Analyze(byte[] file)
    {
        List<string> lines = [];
        try
        {
            PngImage image = PngReader.Read(file);
            ColorInfo info = ColorSpaces.Detect(image);
            if (info.Notice is not null)
            {
                lines.Add("notice: " + info.Notice);
            }

            lines.Add("space: " + ColorSpaces.Name(info.Space) + " (" + info.Source + ")");
            bool[] dark = MarkerFinder.DarkMap(image);
            BoardLayout layout = MarkerFinder.FindLayout(MarkerFinder.Find(dark, image.Width, image.Height));
            int[] turns = layout.Upright ? [0] : [90, 270];
            int boardWidth = OverlayBoard.Columns * layout.Scale;
            int boardHeight = OverlayBoard.Rows * layout.Scale;
            int shownWidth = layout.Upright ? boardWidth : boardHeight;
            int shownHeight = layout.Upright ? boardHeight : boardWidth;
            if (layout.OriginX < 0 || layout.OriginY < 0 || layout.OriginX + shownWidth > image.Width || layout.OriginY + shownHeight > image.Height)
            {
                throw new InvalidDataException("the board does not lie inside the image");
            }

            RegionResult[]? best = null;
            int bestTurn = 0;
            foreach (int turn in turns)
            {
                RegionResult[] results = Compare(image, info.Space, layout, turn);
                if (best is null || Rank(results) < Rank(best))
                {
                    best = results;
                    bestTurn = turn;
                }
            }

            string orientation = bestTurn == 0 ? "upright" : "turned " + bestTurn.ToString(CultureInfo.InvariantCulture) + " degrees clockwise";
            lines.Add("board: " + layout.Scale.ToString(CultureInfo.InvariantCulture) + " pixels per module, " + orientation);
            int failed = 0;
            foreach (RegionResult r in best!)
            {
                bool fail = r.Worst > Tolerance;
                failed += fail ? 1 : 0;
                lines.Add((fail ? "FAIL " : "PASS ") + r.Name + " worst=" + Levels(r.Worst) + (fail ? " (" + r.Bad.ToString(CultureInfo.InvariantCulture) + " pixels over)" : string.Empty));
            }

            lines.Add(failed == 0
                ? "verdict: PASS (" + best.Length.ToString(CultureInfo.InvariantCulture) + " regions)"
                : "verdict: FAIL (" + failed.ToString(CultureInfo.InvariantCulture) + " of " + best.Length.ToString(CultureInfo.InvariantCulture) + " regions)");
            return new CheckResult(failed == 0 ? 0 : 1, lines, best);
        }
        catch (InvalidDataException exception)
        {
            lines.Add("error: " + exception.Message);
            lines.Add("verdict: cannot judge");
            return new CheckResult(2, lines, []);
        }
    }

    private static string Levels(double v) => ((int)Math.Round(v)).ToString(CultureInfo.InvariantCulture);

    // Fewer failed regions first, then the smaller sum of worst differences.
    private static double Rank(RegionResult[] results)
    {
        double rank = 0;
        foreach (RegionResult r in results)
        {
            rank += (r.Worst > Tolerance ? 1000.0 : 0.0) + r.Worst;
        }

        return rank;
    }

    private static RegionResult[] Compare(PngImage image, Space space, BoardLayout layout, int turn)
    {
        int s = layout.Scale;
        int boardWidth = OverlayBoard.Columns * s;
        int boardHeight = OverlayBoard.Rows * s;
        List<RegionResult> results = [];
        foreach (BoardRegion region in OverlayBoard.Regions)
        {
            (double pr, double pg, double pb) = ColorMath.FromSrgb(space, region.PatchColor.R, region.PatchColor.G, region.PatchColor.B);
            double[] patch = [pr, pg, pb];
            double[] blend = patch;
            if (region.Panel is { } panel)
            {
                double a = panel.Alpha / 255.0;
                double er = (panel.Color.R * a) + (region.PatchColor.R * (1.0 - a));
                double eg = (panel.Color.G * a) + (region.PatchColor.G * (1.0 - a));
                double eb = (panel.Color.B * a) + (region.PatchColor.B * (1.0 - a));
                (double br, double bg, double bb) = ColorMath.FromSrgb(space, er, eg, eb);
                blend = [br, bg, bb];
            }

            double worst = 0;
            int bad = 0;
            BoardRect rect = region.Patch;
            for (int by = rect.Y * s; by < (rect.Y + rect.Height) * s; by++)
            {
                for (int bx = rect.X * s; bx < (rect.X + rect.Width) * s; bx++)
                {
                    int ix;
                    int iy;
                    switch (turn)
                    {
                        case 0:
                            ix = layout.OriginX + bx;
                            iy = layout.OriginY + by;
                            break;
                        case 90:
                            ix = layout.OriginX + (boardHeight - 1 - by);
                            iy = layout.OriginY + bx;
                            break;
                        default:
                            ix = layout.OriginX + by;
                            iy = layout.OriginY + (boardWidth - 1 - bx);
                            break;
                    }

                    image.GetRgb(ix, iy, out double r, out double g, out double b);
                    double[] actual = [r, g, b];
                    double diff = 0;
                    int zone = 1;
                    if (region.Panel is { } p)
                    {
                        double d = Shape.SignedDistance(
                            bx + 0.5,
                            by + 0.5,
                            p.Bounds.X * s,
                            p.Bounds.Y * s,
                            p.Bounds.Width * s,
                            p.Bounds.Height * s,
                            p.CornerRadius * s);
                        zone = d < -1.0 ? 0 : d > 1.0 ? 1 : 2;
                    }

                    for (int c = 0; c < 3; c++)
                    {
                        double e = zone == 0 ? blend[c] : patch[c];
                        double channel = zone == 2
                            ? Math.Max(0.0, Math.Max(Math.Min(patch[c], blend[c]) - actual[c], actual[c] - Math.Max(patch[c], blend[c])))
                            : Math.Abs(actual[c] - e);
                        diff = Math.Max(diff, channel);
                    }

                    worst = Math.Max(worst, diff);
                    bad += diff > Tolerance ? 1 : 0;
                }
            }

            results.Add(new RegionResult(region.Name, worst, bad));
        }

        return [.. results];
    }
}

internal enum BlendKind
{
    Srgb,
    ConvertFirst,
    Linear,
}

internal enum Fault
{
    None,
    Veil,
    Tint,
    Fringe,
    Shift,
    MissingMarker,
}

internal sealed class RenderOptions
{
    public int Ppm { get; init; } = 12;

    public int Width { get; init; }

    public int Height { get; init; }

    public int OffsetX { get; init; }

    public int OffsetY { get; init; }

    public Space Target { get; init; }

    public BlendKind Blend { get; init; }

    public int Rotation { get; init; }

    public Fault Fault { get; init; }

    public string? FaultRegion { get; init; }

    public bool Busy { get; init; }
}

internal sealed record RenderedImage(double[] Rgb, int Width, int Height);

// Builds screenshots of the board the way a correct (and a faulty) device would show it.
internal static class Renderer
{
    public static RenderedImage Render(RenderOptions o)
    {
        int s = o.Ppm;
        int bw = OverlayBoard.Columns * s;
        int bh = OverlayBoard.Rows * s;
        double[] board = RenderBoard(o);
        bool rotated = o.Rotation != 0;
        int width = o.Width > 0 ? o.Width : rotated ? bh : bw;
        int height = o.Height > 0 ? o.Height : rotated ? bw : bh;
        double[] img = new double[width * height * 3];
        FillBackground(img, width, height, o.Busy);
        for (int by = 0; by < bh; by++)
        {
            for (int bx = 0; bx < bw; bx++)
            {
                int ix = o.Rotation switch
                {
                    0 => o.OffsetX + bx,
                    90 => o.OffsetX + (bh - 1 - by),
                    _ => o.OffsetX + by,
                };
                int iy = o.Rotation switch
                {
                    0 => o.OffsetY + by,
                    90 => o.OffsetY + bx,
                    _ => o.OffsetY + (bw - 1 - bx),
                };
                for (int c = 0; c < 3; c++)
                {
                    img[(((iy * width) + ix) * 3) + c] = board[(((by * bw) + bx) * 3) + c];
                }
            }
        }

        if (o.Fault == Fault.Veil)
        {
            for (int i = 0; i < img.Length; i++)
            {
                img[i] = (img[i] * 0.75) + (128.0 * 0.25);
            }
        }

        return new RenderedImage(img, width, height);
    }

    public static RenderedImage Resize(RenderedImage source, double factor)
    {
        int w = (int)(source.Width * factor);
        int h = (int)(source.Height * factor);
        double[] rgb = new double[w * h * 3];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int sx = Math.Min(source.Width - 1, (int)(x / factor));
                int sy = Math.Min(source.Height - 1, (int)(y / factor));
                for (int c = 0; c < 3; c++)
                {
                    rgb[(((y * w) + x) * 3) + c] = source.Rgb[(((sy * source.Width) + sx) * 3) + c];
                }
            }
        }

        return new RenderedImage(rgb, w, h);
    }

    private static void FillBackground(double[] img, int width, int height, bool busy)
    {
        double[][] palette = [[20, 20, 20], [240, 240, 240], [200, 60, 60], [60, 60, 200], [120, 200, 120]];
        uint seed = 12345;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                seed = (seed * 1664525) + 1013904223;
                double noise = busy ? ((seed >> 24) & 15) - 8 : 0;
                double[] color = busy ? palette[((x / 13) + ((y / 11) * 7)) % palette.Length] : [30, 30, 30];
                for (int c = 0; c < 3; c++)
                {
                    img[(((y * width) + x) * 3) + c] = Math.Clamp(color[c] + noise, 0, 255);
                }
            }
        }
    }

    private static double[] RenderBoard(RenderOptions o)
    {
        int s = o.Ppm;
        int bw = OverlayBoard.Columns * s;
        int bh = OverlayBoard.Rows * s;
        byte[] baseBits = OverlayBoard.DrawBase(s);
        double[] board = new double[bw * bh * 3];
        int lastKey = -1;
        (double R, double G, double B) last = default;
        for (int i = 0; i < bw * bh; i++)
        {
            int key = (baseBits[(i * 4) + 2] << 16) | (baseBits[(i * 4) + 1] << 8) | baseBits[i * 4];
            if (key != lastKey)
            {
                last = ColorMath.FromSrgb(o.Target, baseBits[(i * 4) + 2], baseBits[(i * 4) + 1], baseBits[i * 4]);
                lastKey = key;
            }

            board[i * 3] = last.R;
            board[(i * 3) + 1] = last.G;
            board[(i * 3) + 2] = last.B;
        }

        if (o.Fault == Fault.MissingMarker)
        {
            BoardRect m = OverlayBoard.Markers[3];
            (double r, double g, double b) = ColorMath.FromSrgb(o.Target, OverlayBoard.Background.R, OverlayBoard.Background.G, OverlayBoard.Background.B);
            for (int y = (m.Y - 1) * s; y < (m.Y + m.Height + 1) * s; y++)
            {
                for (int x = (m.X - 1) * s; x < (m.X + m.Width + 1) * s; x++)
                {
                    board[((y * bw) + x) * 3] = r;
                    board[(((y * bw) + x) * 3) + 1] = g;
                    board[(((y * bw) + x) * 3) + 2] = b;
                }
            }
        }

        foreach (BoardRegion region in OverlayBoard.Regions)
        {
            if (region.Panel is { } panel)
            {
                DrawPanel(board, bw, s, region, panel, o);
            }
        }

        return board;
    }

    private static void DrawPanel(double[] board, int bw, int s, BoardRegion region, BoardPanel panel, RenderOptions o)
    {
        bool faulty = o.FaultRegion == region.Name;
        double a = panel.Alpha / 255.0;
        BoardColor pc = panel.Color;
        BoardColor tc = region.PatchColor;
        (double pr, double pg, double pb) = ColorMath.FromSrgb(o.Target, tc.R, tc.G, tc.B);
        double[] patch = [pr, pg, pb];
        double[] blend;
        switch (o.Blend)
        {
            case BlendKind.ConvertFirst:
                (double qr, double qg, double qb) = ColorMath.FromSrgb(o.Target, pc.R, pc.G, pc.B);
                blend = [(qr * a) + (pr * (1 - a)), (qg * a) + (pg * (1 - a)), (qb * a) + (pb * (1 - a))];
                break;
            case BlendKind.Linear:
                blend =
                [
                    ColorMath.FromLinear((ColorMath.ToLinear(pc.R) * a) + (ColorMath.ToLinear(tc.R) * (1 - a))),
                    ColorMath.FromLinear((ColorMath.ToLinear(pc.G) * a) + (ColorMath.ToLinear(tc.G) * (1 - a))),
                    ColorMath.FromLinear((ColorMath.ToLinear(pc.B) * a) + (ColorMath.ToLinear(tc.B) * (1 - a))),
                ];
                break;
            default:
                (double er, double eg, double eb) = ColorMath.FromSrgb(
                    o.Target,
                    (pc.R * a) + (tc.R * (1 - a)),
                    (pc.G * a) + (tc.G * (1 - a)),
                    (pc.B * a) + (tc.B * (1 - a)));
                blend = [er, eg, eb];
                break;
        }

        if (faulty && o.Fault == Fault.Tint)
        {
            blend[0] += 25;
            blend[2] -= 25;
        }

        double left = panel.Bounds.X * s;
        double top = panel.Bounds.Y * s;
        if (faulty && o.Fault == Fault.Shift)
        {
            left += s;
        }

        double width = panel.Bounds.Width * s;
        double height = panel.Bounds.Height * s;
        double radius = panel.CornerRadius * s;
        for (int y = (int)top - 4; y < (int)(top + height) + 4; y++)
        {
            for (int x = (int)left - 4; x < (int)(left + width) + 4; x++)
            {
                int covered = 0;
                for (int j = 0; j < 4; j++)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        double d = Shape.SignedDistance(x + ((i + 0.5) / 4), y + ((j + 0.5) / 4), left, top, width, height, radius);
                        covered += d < 0 ? 1 : 0;
                    }
                }

                double coverage = covered / 16.0;
                double center = Shape.SignedDistance(x + 0.5, y + 0.5, left, top, width, height, radius);
                bool fringe = faulty && o.Fault == Fault.Fringe && center > 1.0 && center <= 3.0;
                for (int c = 0; c < 3; c++)
                {
                    board[(((y * bw) + x) * 3) + c] = fringe ? 255.0 : patch[c] + (coverage * (blend[c] - patch[c]));
                }
            }
        }
    }
}

internal static class PngWriter
{
    public static byte[] Build(RenderedImage image, int depth, int colorType, IReadOnlyList<(string Type, byte[] Data)> extra, int interlace = 0)
    {
        int channels = colorType == 2 ? 3 : 4;
        int bpp = channels * depth / 8;
        int stride = image.Width * bpp;
        byte[] prev = new byte[stride];
        byte[] cur = new byte[stride];
        using MemoryStream raw = new();
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                for (int c = 0; c < channels; c++)
                {
                    double v = c < 3 ? image.Rgb[(((y * image.Width) + x) * 3) + c] : 255.0;
                    int o = (x * bpp) + (c * depth / 8);
                    if (depth == 8)
                    {
                        cur[o] = (byte)Math.Clamp(Math.Round(v), 0, 255);
                    }
                    else
                    {
                        int w16 = (int)Math.Clamp(Math.Round(v * 257.0), 0, 65535);
                        cur[o] = (byte)(w16 >> 8);
                        cur[o + 1] = (byte)(w16 & 0xFF);
                    }
                }
            }

            // All five filters in turn, so that the reader meets each of them.
            int filter = y % 5;
            raw.WriteByte((byte)filter);
            for (int i = 0; i < stride; i++)
            {
                int a = i >= bpp ? cur[i - bpp] : 0;
                int b = y > 0 ? prev[i] : 0;
                int c = i >= bpp && y > 0 ? prev[i - bpp] : 0;
                int predictor = filter switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    _ => Paeth(a, b, c),
                };
                raw.WriteByte((byte)(cur[i] - predictor));
            }

            (prev, cur) = (cur, prev);
        }

        byte[] compressed;
        using (MemoryStream packed = new())
        {
            using (ZLibStream z = new(packed, CompressionLevel.Fastest, leaveOpen: true))
            {
                z.Write(raw.GetBuffer(), 0, (int)raw.Length);
            }

            compressed = packed.ToArray();
        }

        byte[] header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)image.Width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)image.Height);
        header[8] = (byte)depth;
        header[9] = (byte)colorType;
        header[12] = (byte)interlace;
        using MemoryStream file = new();
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(file, "IHDR", header);
        foreach ((string type, byte[] data) in extra)
        {
            Chunk(file, type, data);
        }

        for (int offset = 0; offset < compressed.Length; offset += 16384)
        {
            Chunk(file, "IDAT", compressed.AsSpan(offset, Math.Min(16384, compressed.Length - offset)));
        }

        Chunk(file, "IEND", []);
        return file.ToArray();
    }

    // Builds an ICC matrix profile with the colorants (D50, nine numbers: r, g, b) and sRGB's curve.
    public static byte[] IccProfile(double[] colorants)
    {
        byte[] p = new byte[128 + 4 + (6 * 12) + (3 * 20) + (3 * 32)];
        BinaryPrimitives.WriteUInt32BigEndian(p, (uint)p.Length);
        BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(8), 0x04200000);
        Encoding.ASCII.GetBytes("mntrRGB XYZ ").CopyTo(p, 12);
        Encoding.ASCII.GetBytes("acsp").CopyTo(p, 36);
        BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(128), 6);
        string[] sigs = ["rXYZ", "gXYZ", "bXYZ", "rTRC", "gTRC", "bTRC"];
        int offset = 132 + (6 * 12);
        for (int t = 0; t < 6; t++)
        {
            int size = t < 3 ? 20 : 32;
            int entry = 132 + (12 * t);
            Encoding.ASCII.GetBytes(sigs[t]).CopyTo(p, entry);
            BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(entry + 4), (uint)offset);
            BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(entry + 8), (uint)size);
            if (t < 3)
            {
                Encoding.ASCII.GetBytes("XYZ ").CopyTo(p, offset);
                for (int k = 0; k < 3; k++)
                {
                    BinaryPrimitives.WriteInt32BigEndian(p.AsSpan(offset + 8 + (4 * k)), (int)Math.Round(colorants[(3 * t) + k] * 65536.0));
                }
            }
            else
            {
                Encoding.ASCII.GetBytes("para").CopyTo(p, offset);
                BinaryPrimitives.WriteUInt16BigEndian(p.AsSpan(offset + 8), 3);
                double[] parameters = [2.4, 1.0 / 1.055, 0.055 / 1.055, 1.0 / 12.92, 0.04045];
                for (int k = 0; k < 5; k++)
                {
                    BinaryPrimitives.WriteInt32BigEndian(p.AsSpan(offset + 12 + (4 * k)), (int)Math.Round(parameters[k] * 65536.0));
                }
            }

            offset += size;
        }

        return p;
    }

    public static (string, byte[]) IccChunk(byte[] profile)
    {
        using MemoryStream m = new();
        m.Write(Encoding.ASCII.GetBytes("test"));
        m.WriteByte(0);
        m.WriteByte(0);
        using (ZLibStream z = new(m, CompressionLevel.Fastest, leaveOpen: true))
        {
            z.Write(profile);
        }

        return ("iCCP", m.ToArray());
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a);
        int pb = Math.Abs(p - b);
        int pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static void Chunk(Stream file, string type, ReadOnlySpan<byte> data)
    {
        byte[] length = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)data.Length);
        file.Write(length);
        byte[] body = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type).CopyTo(body, 0);
        data.CopyTo(body.AsSpan(4));
        file.Write(body);
        BinaryPrimitives.WriteUInt32BigEndian(length, Crc32.Compute(body));
        file.Write(length);
    }
}

internal static class SelfTest
{
    private static readonly double[] s_srgbD50 = [0.4361, 0.2225, 0.0139, 0.3851, 0.7169, 0.0971, 0.1431, 0.0606, 0.7141];
    private static readonly double[] s_p3D50 = [0.5151, 0.2412, -0.0011, 0.2920, 0.6922, 0.0419, 0.1572, 0.0666, 0.7841];
    private static readonly double[] s_adobeD50 = [0.6097, 0.3111, 0.0195, 0.2053, 0.6257, 0.0609, 0.1492, 0.0632, 0.7446];

    private static readonly (string, byte[]) s_srgbChunk = ("sRGB", [0]);
    private static int s_failures;

    public static int Run()
    {
        CheckColorRules();
        CheckColorants();

        // Correct screenshots pass.
        Pass("sRGB, sRGB chunk, 12 pixels per module", Render(new RenderOptions { Ppm = 12 }), 8, 2, s_srgbChunk);
        CheckNotice();
        (string, byte[]) p3Profile = PngWriter.IccChunk(PngWriter.IccProfile(s_p3D50));
        Pass("Display P3, iCCP profile, blend in sRGB then convert", Render(new RenderOptions { Target = Space.DisplayP3 }), 8, 2, p3Profile);
        Pass("Display P3, iCCP profile, convert then blend", Render(new RenderOptions { Target = Space.DisplayP3, Blend = BlendKind.ConvertFirst }), 8, 2, p3Profile);
        Pass("Display P3, cICP chunk", Render(new RenderOptions { Target = Space.DisplayP3 }), 8, 6, ("cICP", [12, 13, 0, 1]));
        Pass("sRGB, cICP chunk", Render(new RenderOptions()), 8, 6, ("cICP", [1, 13, 0, 1]));
        Pass("sRGB, iCCP profile", Render(new RenderOptions()), 8, 2, PngWriter.IccChunk(PngWriter.IccProfile(s_srgbD50)));
        Pass("16 bit, RGBA", Render(new RenderOptions()), 16, 6, s_srgbChunk);
        int w10 = (64 * 10) + 90;
        int h10 = (40 * 10) + 70;
        Pass("10 pixels per module at an offset on a busy background", Render(new RenderOptions { Ppm = 10, Width = w10, Height = h10, OffsetX = 37, OffsetY = 23, Busy = true }), 8, 6, s_srgbChunk);
        Pass("15 pixels per module at an offset on a busy background", Render(new RenderOptions { Ppm = 15, Width = (64 * 15) + 41, Height = (40 * 15) + 55, OffsetX = 19, OffsetY = 30, Busy = true }), 8, 2, s_srgbChunk);
        Pass("turned 90 degrees clockwise", Render(new RenderOptions { Ppm = 10, Rotation = 90, Width = (40 * 10) + 30, Height = (64 * 10) + 30, OffsetX = 11, OffsetY = 9, Busy = true }), 8, 2, s_srgbChunk);
        Pass("turned 90 degrees counterclockwise", Render(new RenderOptions { Ppm = 10, Rotation = 270, Width = (40 * 10) + 30, Height = (64 * 10) + 30, OffsetX = 11, OffsetY = 9, Busy = true }), 8, 2, s_srgbChunk);

        // Faults fail, and a local fault names only its region.
        CheckResult veil = Analyze(Render(new RenderOptions { Fault = Fault.Veil }), 8, 2, s_srgbChunk);
        Expect("a grey veil fails", veil.Exit == 1 && Failed(veil).Contains("bare-black") && Failed(veil).Count >= 10);
        Local("a tint on one panel", Fault.Tint, "grey-50-on-white");
        Local("a white fringe around a rounded panel", Fault.Fringe, "round-dark-opaque");
        Local("a shifted panel", Fault.Shift, "green-60-on-purple");
        CheckResult linear = Analyze(Render(new RenderOptions { Blend = BlendKind.Linear }), 8, 2, s_srgbChunk);
        int panels = OverlayBoard.Regions.Count(r => r.Panel is not null);
        Expect("a blend in linear light fails", linear.Exit == 1 && Failed(linear).Count * 2 > panels);

        // What cannot be judged ends with exit code 2.
        Unjudged("a missing marker", Png(Render(new RenderOptions { Fault = Fault.MissingMarker }), 8, 2, s_srgbChunk));
        Unjudged("a resized image", Png(Renderer.Resize(Render(new RenderOptions { Ppm = 15 }), 0.75), 8, 2, s_srgbChunk));
        Unjudged("a JPEG header", [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01]);
        byte[] whole = Png(Render(new RenderOptions { Ppm = 6 }), 8, 2, s_srgbChunk);
        Unjudged("a truncated file", whole[..(whole.Length / 2)]);
        byte[] corrupt = (byte[])whole.Clone();
        corrupt[IdatData(corrupt) + 5] ^= 0x40;
        Unjudged("a bad CRC", corrupt);
        Unjudged("a PQ cICP chunk", Png(Render(new RenderOptions { Ppm = 6 }), 8, 2, ("cICP", [9, 16, 0, 1])));
        Unjudged("an HLG cICP chunk", Png(Render(new RenderOptions { Ppm = 6 }), 8, 2, ("cICP", [9, 18, 0, 1])));
        Unjudged("another color space (an Adobe RGB profile)", Png(Render(new RenderOptions { Ppm = 6 }), 8, 2, PngWriter.IccChunk(PngWriter.IccProfile(s_adobeD50))));
        Unjudged("an interlaced file", PngWriter.Build(Render(new RenderOptions { Ppm = 6 }), 8, 2, [s_srgbChunk], 1));

        Console.Out.WriteLine(s_failures == 0 ? "self-test: all checks passed" : "self-test: " + s_failures.ToString(CultureInfo.InvariantCulture) + " checks failed");
        return s_failures == 0 ? 0 : 1;
    }

    private static RenderedImage Render(RenderOptions o) => Renderer.Render(o);

    private static byte[] Png(RenderedImage image, int depth, int colorType, params (string, byte[])[] extra) =>
        PngWriter.Build(image, depth, colorType, extra);

    private static CheckResult Analyze(RenderedImage image, int depth, int colorType, params (string, byte[])[] extra) =>
        BlendCheck.Analyze(Png(image, depth, colorType, extra));

    private static HashSet<string> Failed(CheckResult result) => [.. result.Regions.Where(r => r.Worst > BlendCheck.Tolerance).Select(r => r.Name)];

    private static void Expect(string name, bool condition)
    {
        Console.Out.WriteLine((condition ? "ok:   " : "FAIL: ") + name);
        s_failures += condition ? 0 : 1;
    }

    private static void Pass(string name, RenderedImage image, int depth, int colorType, params (string, byte[])[] extra)
    {
        CheckResult result = Analyze(image, depth, colorType, extra);
        Expect("passes: " + name, result.Exit == 0);
        if (result.Exit != 0)
        {
            foreach (string line in result.Lines.Where(l => !l.StartsWith("PASS", StringComparison.Ordinal)))
            {
                Console.Out.WriteLine("      " + line);
            }
        }
    }

    private static void CheckNotice()
    {
        CheckResult result = Analyze(Render(new RenderOptions { Ppm = 8 }), 8, 2);
        Expect("passes with a notice: no color space", result.Exit == 0 && result.Lines.Any(l => l.StartsWith("notice:", StringComparison.Ordinal)));
    }

    private static void Local(string name, Fault fault, string region)
    {
        CheckResult result = Analyze(Render(new RenderOptions { Fault = fault, FaultRegion = region }), 8, 2, s_srgbChunk);
        HashSet<string> failed = Failed(result);
        Expect("fails and names only " + region + ": " + name, result.Exit == 1 && failed.Count == 1 && failed.Contains(region) && result.Lines.Any(l => l.StartsWith("FAIL " + region + " ", StringComparison.Ordinal)));
    }

    private static void Unjudged(string name, byte[] file)
    {
        CheckResult result = BlendCheck.Analyze(file);
        Expect("exit code 2: " + name, result.Exit == 2 && result.Lines[^1] == "verdict: cannot judge");
    }

    private static int IdatData(byte[] png)
    {
        int pos = 8;
        while (pos + 12 <= png.Length)
        {
            int len = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(pos));
            if (Encoding.ASCII.GetString(png, pos + 4, 4) == "IDAT")
            {
                return pos + 8;
            }

            pos += 12 + len;
        }

        throw new InvalidOperationException("no IDAT chunk");
    }

    // The colorants that the tool computes agree with the published ones of the two spaces.
    private static void CheckColorants()
    {
        bool ok = true;
        foreach ((Space space, double[] known) in new[] { (Space.Srgb, s_srgbD50), (Space.DisplayP3, s_p3D50) })
        {
            double[] computed = ColorMath.Colorants(space);
            for (int c = 0; c < 3; c++)
            {
                for (int k = 0; k < 3; k++)
                {
                    ok &= Math.Abs(computed[(3 * k) + c] - known[(3 * c) + k]) <= 0.002;
                }
            }
        }

        Expect("computed colorants match the published ones", ok);
    }

    // The two legitimate blends differ by at most 3 levels; a blend in linear light by more than 10
    // in most panel regions.
    private static void CheckColorRules()
    {
        int worst = 0;
        string worstName = string.Empty;
        int linearFar = 0;
        int panels = 0;
        foreach (BoardRegion region in OverlayBoard.Regions)
        {
            if (region.Panel is not { } panel)
            {
                continue;
            }

            panels++;
            double a = panel.Alpha / 255.0;
            double[] pc = [panel.Color.R, panel.Color.G, panel.Color.B];
            double[] tc = [region.PatchColor.R, region.PatchColor.G, region.PatchColor.B];
            double[] enc = new double[3];
            double[] lin = new double[3];
            for (int c = 0; c < 3; c++)
            {
                enc[c] = (pc[c] * a) + (tc[c] * (1 - a));
                lin[c] = ColorMath.FromLinear((ColorMath.ToLinear(pc[c]) * a) + (ColorMath.ToLinear(tc[c]) * (1 - a)));
            }

            (double ar, double ag, double ab) = ColorMath.FromSrgb(Space.DisplayP3, enc[0], enc[1], enc[2]);
            (double qr, double qg, double qb) = ColorMath.FromSrgb(Space.DisplayP3, pc[0], pc[1], pc[2]);
            (double tr, double tg, double tb) = ColorMath.FromSrgb(Space.DisplayP3, tc[0], tc[1], tc[2]);
            double[] first = [ar, ag, ab];
            double[] second = [(qr * a) + (tr * (1 - a)), (qg * a) + (tg * (1 - a)), (qb * a) + (tb * (1 - a))];
            int diff = 0;
            int far = 0;
            for (int c = 0; c < 3; c++)
            {
                diff = Math.Max(diff, (int)Math.Abs(Math.Round(first[c]) - Math.Round(second[c])));
                far = Math.Max(far, (int)Math.Abs(Math.Round(lin[c]) - Math.Round(enc[c])));
            }

            if (diff > worst)
            {
                worst = diff;
                worstName = region.Name;
            }

            linearFar += far > 10 ? 1 : 0;
            if (diff > 3 || far <= 10)
            {
                Console.Out.WriteLine("      " + region.Name + ": sRGB/P3 blend difference " + diff.ToString(CultureInfo.InvariantCulture) + ", linear-light difference " + far.ToString(CultureInfo.InvariantCulture));
            }
        }

        Expect("blending in sRGB or in Display P3 differs by at most 3 levels (worst " + worst.ToString(CultureInfo.InvariantCulture) + ", " + worstName + ")", worst <= 3);
        Expect("a blend in linear light differs by more than 10 levels in most panel regions (" + linearFar.ToString(CultureInfo.InvariantCulture) + " of " + panels.ToString(CultureInfo.InvariantCulture) + ")", linearFar * 2 > panels);
    }
}
