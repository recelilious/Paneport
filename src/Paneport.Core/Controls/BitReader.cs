// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using System.Text.Unicode;

namespace Paneport.Core.Controls;

// Reads what BitWriter wrote. Behind the end, and after a text that is none, it is broken and gives zeros, so that
// whoever reads asks once, when all is read.
internal sealed class BitReader(byte[] bytes)
{
    private int _at;

    public bool IsBroken { get; private set; }

    public int Read(int width)
    {
        if (IsBroken || _at + width > bytes.Length * 8)
        {
            IsBroken = true;
            return 0;
        }

        var value = 0;
        for (var end = _at + width; _at < end; _at++)
        {
            value = (value << 1) | ((bytes[_at / 8] >> (7 - (_at % 8))) & 1);
        }

        return value;
    }

    public bool ReadFlag() => Read(1) == 1;

    public string ReadText(int widthOfLength)
    {
        var text = new byte[Read(widthOfLength)];
        for (var i = 0; i < text.Length; i++)
        {
            text[i] = (byte)Read(8);
        }

        if (Utf8.IsValid(text))
        {
            return Encoding.UTF8.GetString(text);
        }

        IsBroken = true;
        return string.Empty;
    }
}
