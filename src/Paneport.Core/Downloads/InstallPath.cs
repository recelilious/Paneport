// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;

namespace Paneport.Core.Downloads;

// Checks the paths that manifests bring (docs/design/library-and-downloads.md section 9). They come
// from outside, so each one is checked before anything is created: a name that passes is one
// relative path of plain parts that is safe on NTFS, on APFS and under Wine.
internal static class InstallPath
{
    // A longer path is refused, so that nothing can ask for a very deep tree.
    internal const int MaxLength = 1024;

    internal const int MaxPartBytes = 255;

    private const string BadChars = "<>:\"|?*";

    // Splits at both kinds of slash and checks every part. The result has the parts joined by '/'.
    internal static bool TryParse(string name, out string path)
    {
        path = string.Empty;
        if (string.IsNullOrEmpty(name) || name.Length > MaxLength)
        {
            return false;
        }

        var start = 0;
        var hasBackslash = false;
        for (var i = 0; i <= name.Length; i++)
        {
            if (i < name.Length && name[i] is not ('\\' or '/'))
            {
                continue;
            }

            hasBackslash |= i < name.Length && name[i] == '\\';
            if (!IsPart(name.AsSpan(start, i - start)))
            {
                return false;
            }

            start = i + 1;
        }

        path = hasBackslash ? name.Replace('\\', '/') : name;
        return true;
    }

    // The install folder's name is one plain part.
    internal static bool IsFolderName(string name) =>
        name is not null && name.Length <= MaxPartBytes && name.AsSpan().IndexOfAny('\\', '/') < 0 && IsPart(name);

    // Turns a checked path into a path of this system below a root.
    internal static string Combine(string root, string path) =>
        Path.Combine(root, Path.DirectorySeparatorChar == '/' ? path : path.Replace('/', Path.DirectorySeparatorChar));

    private static bool IsPart(ReadOnlySpan<char> part)
    {
        if (part.IsEmpty || part is "." or "..")
        {
            return false;
        }

        if (part[^1] is '.' or ' ')
        {
            return false;
        }

        for (var i = 0; i < part.Length; i++)
        {
            var c = part[i];
            if (char.IsControl(c) || BadChars.Contains(c, StringComparison.Ordinal))
            {
                return false;
            }

            if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= part.Length || !char.IsLowSurrogate(part[i + 1]))
                {
                    return false;
                }

                i++;
            }
            else if (char.IsLowSurrogate(c))
            {
                return false;
            }
        }

        return Encoding.UTF8.GetByteCount(part) <= MaxPartBytes && !IsDeviceName(part);
    }

    // Windows reserves these names, with any extension, in every folder.
    private static bool IsDeviceName(ReadOnlySpan<char> part)
    {
        var dot = part.IndexOf('.');
        var stem = (dot < 0 ? part : part[..dot]).TrimEnd(' ');
        if (stem.Length is < 3 or > 6)
        {
            return false;
        }

        if (stem.Equals("CON", StringComparison.OrdinalIgnoreCase)
            || stem.Equals("PRN", StringComparison.OrdinalIgnoreCase)
            || stem.Equals("AUX", StringComparison.OrdinalIgnoreCase)
            || stem.Equals("NUL", StringComparison.OrdinalIgnoreCase)
            || stem.Equals("CONIN$", StringComparison.OrdinalIgnoreCase)
            || stem.Equals("CONOUT$", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (stem.Length != 4)
        {
            return false;
        }

        var prefix = stem[..3];
        var number = stem[3];
        return (prefix.Equals("COM", StringComparison.OrdinalIgnoreCase) || prefix.Equals("LPT", StringComparison.OrdinalIgnoreCase))
            && (number is >= '1' and <= '9' or '¹' or '²' or '³');
    }
}
