// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace Paneport.Core.Controls;

/// <summary>
/// A preset as one text of letters and digits, which the user copies and pastes on another device
/// (C-0008 section 7). The files of the user's own presets hold the same text.
/// </summary>
/// <remarks>
/// <para>
/// One preset gives one text, and one text one preset. It is scrambled so that it is copied as one piece, which keeps
/// nothing secret.
/// </para>
/// <para>
/// A text comes from anyone. It is taken in whole or not at all, and a preset that comes out of it is within the
/// limits.
/// </para>
/// </remarks>
public static partial class ControlPresetCode
{
    /// <summary>The longest text that the app reads.</summary>
    public const int MaxTextLength = 4000;

    private const string Digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
    private const int DigitsOfLength = 2;
    private const int BytesOfSum = 4;

    /// <summary>Writes a preset as a text.</summary>
    /// <param name="preset">The preset, within the limits.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentException">The preset breaks a limit.</exception>
    public static string Write(ControlPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        if (ControlPresetRules.BrokenBy(preset) is { } broken)
        {
            throw new ArgumentException($"The preset breaks a limit: {broken}.", nameof(preset));
        }

        return TextOf(ControlPresetBits.Pack(preset), ControlPresetBits.FormOf(preset));
    }

    /// <summary>Finds a preset in a text that the user pasted, which may hold other words around it.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The preset, or why there is none.</returns>
    public static ControlPresetCodeResult Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > MaxTextLength)
        {
            return new(null, ControlPresetCodeProblem.TooLong);
        }

        var mark = MarkOfAnyVersion().Match(text);
        if (!mark.Success)
        {
            return new(null, ControlPresetCodeProblem.NoPreset);
        }

        var form = Enum.GetValues<ControlPresetForm>().FirstOrDefault(known => MarkOf(known) == mark.Value);
        if (form == default)
        {
            return new(null, ControlPresetCodeProblem.Newer);
        }

        if (DigitsBehind(text.AsSpan(mark.Index + mark.Length)) is not { } digits || ContentOf(digits) is not { } content)
        {
            return new(null, ControlPresetCodeProblem.Damaged);
        }

        var (preset, isNewer) = ControlPresetBits.Unpack(content, form);
        if (isNewer)
        {
            return new(null, ControlPresetCodeProblem.Newer);
        }

        // A text that the app would not write itself is refused, so that a preset has no second one.
        return preset is not null
            && ControlPresetRules.BrokenBy(preset) is null
            && Write(preset) == MarkOf(form) + digits
            ? new(preset, ControlPresetCodeProblem.None)
            : new(null, ControlPresetCodeProblem.NotUnderstood);
    }

    // Puts the bits of a preset into a text.
    internal static string TextOf(byte[] content, ControlPresetForm form)
    {
        var sum = SumOf(content);

        // The 1 in front keeps zeros at the beginning of the content.
        byte[] all = [1, .. content, 0, 0, 0, 0];
        Scramble(all.AsSpan(1..^BytesOfSum), sum);
        BinaryPrimitives.WriteUInt32BigEndian(all.AsSpan(^BytesOfSum..), sum);
        var digits = new List<char>();
        for (var number = new BigInteger(all, isUnsigned: true, isBigEndian: true); !number.IsZero;)
        {
            number = BigInteger.DivRem(number, Digits.Length, out var digit);
            digits.Add(Digits[(int)digit]);
        }

        digits.Reverse();
        var count = $"{Digits[digits.Count / Digits.Length]}{Digits[digits.Count % Digits.Length]}";
        return $"{MarkOf(form)}{count}{string.Concat(digits)}";
    }

    // The version of the form in front of the text. Another form of the bits gets another one, and texts of the ones
    // before stay readable.
    private static string MarkOf(ControlPresetForm form) => string.Create(CultureInfo.InvariantCulture, $"PP{(int)form}-");

    // The digits behind the mark, of which the first ones say how many follow. Messengers break a long text into
    // lines, and words may stand behind it. Null when some are missing.
    private static string? DigitsBehind(ReadOnlySpan<char> text)
    {
        var digits = new StringBuilder();
        var count = DigitsOfLength;
        foreach (var character in text)
        {
            if (char.IsWhiteSpace(character))
            {
                continue;
            }

            if (!char.IsAsciiLetterOrDigit(character))
            {
                return null;
            }

            digits.Append(character);
            if (digits.Length == DigitsOfLength)
            {
                count += (ValueOf(digits[0]) * Digits.Length) + ValueOf(digits[1]);
            }

            if (digits.Length == count)
            {
                return digits.ToString();
            }
        }

        return null;
    }

    // The bits of the preset, or null when the check sum does not fit them.
    private static byte[]? ContentOf(string digits)
    {
        var number = BigInteger.Zero;
        foreach (var digit in digits.AsSpan(DigitsOfLength))
        {
            number = (number * Digits.Length) + ValueOf(digit);
        }

        var all = number.ToByteArray(isUnsigned: true, isBigEndian: true);
        if (all.Length <= 1 + BytesOfSum || all[0] != 1)
        {
            return null;
        }

        var sum = BinaryPrimitives.ReadUInt32BigEndian(all.AsSpan(^BytesOfSum..));
        var content = all[1..^BytesOfSum];
        Scramble(content, sum);
        return SumOf(content) == sum ? content : null;
    }

    private static int ValueOf(char digit) => Digits.IndexOf(digit, StringComparison.Ordinal);

    // The CRC-32 of Ethernet and ZIP.
    private static uint SumOf(ReadOnlySpan<byte> content)
    {
        var sum = uint.MaxValue;
        foreach (var value in content)
        {
            sum ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                sum = (sum >> 1) ^ ((sum & 1) * 0xEDB88320);
            }
        }

        return ~sum;
    }

    // Changes every byte by a row of numbers that starts from the sum, and back the same way, so that another preset
    // gives another text from its beginning on.
    private static void Scramble(Span<byte> content, uint sum)
    {
        foreach (ref var value in content)
        {
            sum = (sum * 1664525) + 1013904223;
            value ^= (byte)(sum >> 24);
        }
    }

    [GeneratedRegex("PP[1-9][0-9]{0,2}-")]
    private static partial Regex MarkOfAnyVersion();
}
