// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Receiving;
using Xunit;

namespace Paneport.Core.Tests.Receiving;

// The bytes of one part out of an array, a few at a time, as a connection gives them. It can end at any byte.
internal sealed class PartOf(byte[] line, long at, long length) : IPartBytes
{
    private long _sent;

    // How many bytes come before the connection ends.
    public long StopAfter { get; init; } = long.MaxValue;

    public int Piece { get; init; } = 7;

    // What happens before each read, with the bytes that were given so far.
    public Func<long, CancellationToken, Task>? Before { get; init; }

    public long Given => _sent;

    public async ValueTask<ReadOnlyMemory<byte>> ReadAsync(CancellationToken cancellationToken)
    {
        if (Before is not null)
        {
            await Before(_sent, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (_sent >= StopAfter)
        {
            throw new OperationCanceledException("The connection ended.");
        }

        var count = (int)Math.Min(Piece, Math.Min(length - _sent, StopAfter - _sent));
        Assert.True(count > 0, "More was read than the part has.");
        var piece = line.AsMemory((int)(at + _sent), count);
        _sent += count;
        return piece;
    }
}
