// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;

namespace Paneport.Core.Controls;

// Writes numbers and texts bit by bit, the highest bit first. Zeros fill the last byte.
internal sealed class BitWriter
{
    private readonly List<byte> _bytes = [];
    private int _free;

    public void Write(int value, int width)
    {
        // A number that does not fit would come back as another one.
        ArgumentOutOfRangeException.ThrowIfNotEqual((uint)value >> width, 0u, nameof(value));
        for (var bit = width - 1; bit >= 0; bit--)
        {
            if (_free == 0)
            {
                _bytes.Add(0);
                _free = 8;
            }

            _free--;
            _bytes[^1] |= (byte)(((value >> bit) & 1) << _free);
        }
    }

    public void Write(bool value) => Write(value ? 1 : 0, 1);

    // The length in bytes, and then the text in UTF-8.
    public void Write(string text, int widthOfLength)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        Write(bytes.Length, widthOfLength);
        foreach (var value in bytes)
        {
            Write(value, 8);
        }
    }

    public byte[] ToArray() => [.. _bytes];
}
