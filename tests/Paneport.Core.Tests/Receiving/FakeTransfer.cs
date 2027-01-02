// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers;
using Paneport.Core.Receiving;

namespace Paneport.Core.Tests.Receiving;

// A transfer whose answers a test sets. Without a setting it takes every list and reads every part whole.
internal sealed class FakeTransfer : ITransfer
{
    private readonly Lock _lock = new();
    private readonly List<byte[]> _lists = [];
    private readonly List<PartCall> _parts = [];
    private readonly ArrayBufferWriter<byte> _received = new();
    private int _looks;
    private int _cancelled;

    public TransferStatus Status { get; set; } = TransferStatus.Nothing;

    public Func<byte[], CancellationToken, Task<TransferReply>>? OnList { get; set; }

    public Func<PartCall, IPartBytes, CancellationToken, Task<TransferReply>>? OnPart { get; set; }

    public int Looks => Volatile.Read(ref _looks);

    // How many calls ended because they were cancelled.
    public int Cancelled => Volatile.Read(ref _cancelled);

    public IReadOnlyList<byte[]> Lists
    {
        get
        {
            lock (_lock)
            {
                return [.. _lists];
            }
        }
    }

    public IReadOnlyList<PartCall> Parts
    {
        get
        {
            lock (_lock)
            {
                return [.. _parts];
            }
        }
    }

    // The bytes of all parts, in the order in which they were read.
    public byte[] Received
    {
        get
        {
            lock (_lock)
            {
                return _received.WrittenSpan.ToArray();
            }
        }
    }

    public TransferStatus Look()
    {
        _ = Interlocked.Increment(ref _looks);
        return Status;
    }

    public async Task<TransferReply> TakeListAsync(ReadOnlyMemory<byte> json, CancellationToken cancellationToken)
    {
        var list = json.ToArray();
        lock (_lock)
        {
            _lists.Add(list);
        }

        return await CountedAsync(
            () => OnList?.Invoke(list, cancellationToken) ?? Task.FromResult(new TransferReply(Status)));
    }

    public async Task<TransferReply> TakePartAsync(
        int list, long at, long length, IPartBytes bytes, CancellationToken cancellationToken)
    {
        var call = new PartCall(list, at, length);
        lock (_lock)
        {
            _parts.Add(call);
        }

        return await CountedAsync(
            () => OnPart?.Invoke(call, bytes, cancellationToken) ?? ReadAllAsync(call, bytes, cancellationToken));
    }

    public async Task<TransferReply> ReadAllAsync(
        PartCall call, IPartBytes bytes, CancellationToken cancellationToken)
    {
        for (long done = 0; done < call.Length;)
        {
            var piece = await bytes.ReadAsync(cancellationToken);
            lock (_lock)
            {
                _received.Write(piece.Span);
            }

            done += piece.Length;
        }

        return new TransferReply(Status);
    }

    private async Task<TransferReply> CountedAsync(Func<Task<TransferReply>> work)
    {
        try
        {
            return await work();
        }
        catch (OperationCanceledException)
        {
            _ = Interlocked.Increment(ref _cancelled);
            throw;
        }
    }
}

internal sealed record PartCall(int List, long At, long Length);
