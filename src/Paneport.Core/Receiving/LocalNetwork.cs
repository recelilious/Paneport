// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers.Binary;
using System.Net;

namespace Paneport.Core.Receiving;

/// <summary>Which computers the server hears at all.</summary>
internal static class LocalNetwork
{
    /// <summary>
    /// Says whether a computer's address is one of a local network: a private or link-local one, or one of the phone's
    /// own network.
    /// </summary>
    internal static bool IsNear(IPAddress computer, LocalAddress own)
    {
        var address = computer.IsIPv4MappedToIPv6 ? computer.MapToIPv4() : computer;
        Span<byte> theirs = stackalloc byte[4];
        if (!address.TryWriteBytes(theirs, out var length) || length != theirs.Length)
        {
            return false;
        }

        // The private ranges of RFC 1918 and the link-local one of RFC 3927.
        if (theirs[0] == 10
            || (theirs[0] == 172 && (theirs[1] & 0xF0) == 16)
            || (theirs[0] == 192 && theirs[1] == 168)
            || (theirs[0] == 169 && theirs[1] == 254))
        {
            return true;
        }

        // A prefix of no bits would make the whole internet the phone's own network.
        Span<byte> ours = stackalloc byte[4];
        if (own.PrefixLength is < 1 or > 32 || !own.Address.TryWriteBytes(ours, out length) || length != ours.Length)
        {
            return false;
        }

        var mask = uint.MaxValue << (32 - own.PrefixLength);
        return (BinaryPrimitives.ReadUInt32BigEndian(theirs) & mask)
            == (BinaryPrimitives.ReadUInt32BigEndian(ours) & mask);
    }
}
