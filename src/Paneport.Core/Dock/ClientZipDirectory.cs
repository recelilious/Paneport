// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers.Binary;

namespace Paneport.Core.Dock;

// Reads a zip file's central directory before the zip reader of .NET does. That one makes an object for
// every header that it finds, whatever number the end record states, so a file with millions of tiny
// ones would cost much memory before anyone could count them. It also does not say how an entry is
// packed until the entry is read.
internal static class ClientZipDirectory
{
    private const uint EndSignature = 0x06054b50;
    private const uint Zip64LocatorSignature = 0x07064b50;
    private const uint Zip64EndSignature = 0x06064b50;
    private const uint HeaderSignature = 0x02014b50;
    private const int EndLength = 22;
    private const int Zip64LocatorLength = 20;
    private const int Zip64EndLength = 56;
    private const int HeaderLength = 46;
    private const int MaxCommentLength = ushort.MaxValue;

    // The number of the compression method of each entry, in the order of the directory, or null when
    // there are more entries than the limit. First the number that the end record states counts, and
    // then the headers that are there. The stream's position moves.
    internal static IReadOnlyList<ushort>? ReadMethods(Stream zip, int limit)
    {
        var tail = new byte[(int)Math.Min(zip.Length, EndLength + MaxCommentLength + Zip64LocatorLength)];
        zip.Position = zip.Length - tail.Length;
        zip.ReadExactly(tail);
        var end = tail.Length - EndLength;
        while (end >= 0 && BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(end)) != EndSignature)
        {
            end--;
        }

        if (end < 0)
        {
            throw new InvalidDataException("The zip file has no end record.");
        }

        var record = tail.AsSpan(end);
        ulong stated = BinaryPrimitives.ReadUInt16LittleEndian(record[10..]);
        ulong start = BinaryPrimitives.ReadUInt32LittleEndian(record[16..]);
        var disk = BinaryPrimitives.ReadUInt16LittleEndian(record[4..]);
        if ((stated == ushort.MaxValue || start == uint.MaxValue || disk == ushort.MaxValue)
            && end >= Zip64LocatorLength
            && BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(end - Zip64LocatorLength)) == Zip64LocatorSignature)
        {
            var zip64 = Read(zip, BinaryPrimitives.ReadUInt64LittleEndian(tail.AsSpan(end - Zip64LocatorLength + 8)), Zip64EndLength);
            if (BinaryPrimitives.ReadUInt32LittleEndian(zip64) != Zip64EndSignature)
            {
                throw new InvalidDataException("The zip file's large end record is not where it should be.");
            }

            stated = BinaryPrimitives.ReadUInt64LittleEndian(zip64.AsSpan(32));
            start = BinaryPrimitives.ReadUInt64LittleEndian(zip64.AsSpan(48));
        }

        if (stated > (ulong)limit)
        {
            return null;
        }

        var methods = new List<ushort>();
        while (methods.Count <= limit && start <= (ulong)zip.Length && (ulong)zip.Length - start >= HeaderLength)
        {
            var header = Read(zip, start, HeaderLength);
            if (BinaryPrimitives.ReadUInt32LittleEndian(header) != HeaderSignature)
            {
                break;
            }

            methods.Add(BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(10)));
            start += HeaderLength
                + (ulong)BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(28))
                + BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(30))
                + BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(32));
        }

        return methods.Count > limit ? null : methods;
    }

    private static byte[] Read(Stream zip, ulong position, int length)
    {
        if (position > (ulong)zip.Length || (ulong)zip.Length - position < (ulong)length)
        {
            throw new InvalidDataException("A part of the zip file's directory lies outside the file.");
        }

        var bytes = new byte[length];
        zip.Position = (long)position;
        zip.ReadExactly(bytes);
        return bytes;
    }
}
