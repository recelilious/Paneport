// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers;
using System.Globalization;
using System.Text;

namespace Paneport.Core.Receiving;

/// <summary>The head of a request, once it was found to be one that the app takes.</summary>
internal sealed record HttpHead(
    string Method,
    string Path,
    string Query,
    long? ContentLength,
    string? Host,
    string? Origin,
    string? Session,
    bool Closes)
{
    // Eighteen digits are less than the largest long, so that none of them can overflow.
    private const int LengthDigits = 18;

    // What stands in a method or a target: ASCII that is seen, so no space and no control character.
    private static readonly SearchValues<byte> s_visible = SearchValues.Create(
        "!\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~"u8);

    /// <summary>Reads a head without its empty line. Null and the status code for one that is refused.</summary>
    internal static HttpHead? Parse(ReadOnlySpan<byte> head, out int refusal)
    {
        refusal = 400;
        if (!TakeLine(ref head, out var line) || !ReadRequestLine(line, out var method, out var target))
        {
            return null;
        }

        string? length = null;
        string? host = null;
        string? origin = null;
        string? session = null;
        var closes = false;
        while (!head.IsEmpty)
        {
            // A line that goes on from the one before it, and a name with room in it, are read in more than one way
            // by others; so neither is read at all.
            if (!TakeLine(ref head, out line) || line.IsEmpty || line[0] is (byte)' ' or (byte)'\t')
            {
                return null;
            }

            var colon = line.IndexOf((byte)':');
            if (colon <= 0 || line[..colon].IndexOfAny((byte)' ', (byte)'\t') >= 0)
            {
                return null;
            }

            var name = line[..colon];
            var value = Encoding.Latin1.GetString(line[(colon + 1)..].Trim(" \t"u8));
            if (Ascii.EqualsIgnoreCase(name, "Host"u8))
            {
                if (!Take(ref host, value))
                {
                    return null;
                }
            }
            else if (Ascii.EqualsIgnoreCase(name, "Origin"u8))
            {
                if (!Take(ref origin, value))
                {
                    return null;
                }
            }
            else if (Ascii.EqualsIgnoreCase(name, "Content-Length"u8))
            {
                if (!Take(ref length, value))
                {
                    return null;
                }
            }
            else if (Ascii.EqualsIgnoreCase(name, "Paneport-Session"u8))
            {
                if (!Take(ref session, value))
                {
                    return null;
                }
            }
            else if (Ascii.EqualsIgnoreCase(name, "Transfer-Encoding"u8))
            {
                return null;
            }
            else if (Ascii.EqualsIgnoreCase(name, "Connection"u8))
            {
                var options = value.Split(',', StringSplitOptions.TrimEntries);
                closes |= options.Contains("close", StringComparer.OrdinalIgnoreCase);
            }
        }

        long? contentLength = null;
        if (length is not null)
        {
            if (length.Length > LengthDigits
                || !long.TryParse(length, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                return null;
            }

            contentLength = number;
        }

        if (method == "GET" && contentLength > 0)
        {
            return null;
        }

        var question = target.IndexOf('?', StringComparison.Ordinal);
        refusal = 0;
        return new HttpHead(
            method,
            question < 0 ? target : target[..question],
            question < 0 ? string.Empty : target[(question + 1)..],
            contentLength,
            host,
            origin,
            session,
            closes);
    }

    // The next line without its CR LF. False for one with a control character in it, a CR or LF on its own among
    // them.
    private static bool TakeLine(ref ReadOnlySpan<byte> rest, out ReadOnlySpan<byte> line)
    {
        var end = rest.IndexOf("\r\n"u8);
        line = end < 0 ? rest : rest[..end];
        rest = end < 0 ? default : rest[(end + 2)..];
        foreach (var value in line)
        {
            if (value < ' ' && value != '\t')
            {
                return false;
            }
        }

        return true;
    }

    private static bool ReadRequestLine(ReadOnlySpan<byte> line, out string method, out string target)
    {
        method = string.Empty;
        target = string.Empty;
        var first = line.IndexOf((byte)' ');
        var last = line.LastIndexOf((byte)' ');
        if (first <= 0 || last == first || !line[(last + 1)..].SequenceEqual("HTTP/1.1"u8))
        {
            return false;
        }

        var verb = line[..first];
        var path = line[(first + 1)..last];
        if (verb.ContainsAnyExcept(s_visible) || path.ContainsAnyExcept(s_visible) || path is not [(byte)'/', ..])
        {
            return false;
        }

        method = Encoding.ASCII.GetString(verb);
        target = Encoding.ASCII.GetString(path);
        return true;
    }

    // Each of these headers says one thing, so a second one is refused.
    private static bool Take(ref string? field, string value)
    {
        if (field is not null)
        {
            return false;
        }

        field = value;
        return true;
    }
}
