// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Dock;

namespace Paneport.Core.Tests.Dock;

// Serves bytes by address, records each address that was asked for and how many bytes were read.
internal sealed class FakeClientPackageSource : IClientPackageSource
{
    private readonly Dictionary<string, byte[]> _bytes = new(StringComparer.Ordinal);

    public List<Uri> Requests { get; } = [];

    public long BytesRead { get; private set; }

    // Called after each read, so that a test can cancel while a package is on its way.
    public Action? AfterRead { get; set; }

    public bool FailRequests { get; set; }

    public bool FailAfterFirstRead { get; set; }

    // What each request throws, when set.
    public Exception? Failure { get; set; }

    public void Serve(Uri address, byte[] bytes) => _bytes[address.AbsoluteUri] = bytes;

    public Task<Stream> OpenAsync(Uri address, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Requests.Add(address);
        if (Failure is { } failure)
        {
            throw failure;
        }

        if (FailRequests || !_bytes.TryGetValue(address.AbsoluteUri, out var bytes))
        {
            throw new IOException("No such package.");
        }

        return Task.FromResult<Stream>(new CountingStream(this, bytes));
    }

    private sealed class CountingStream(FakeClientPackageSource owner, byte[] bytes) : Stream
    {
        // Small reads, so that a stream that is too long is cut off early and the fake can show it.
        private const int Chunk = 1024;
        private int _position;
        private int _reads;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (owner.FailAfterFirstRead && _reads == 1)
            {
                throw new IOException("The connection was lost.");
            }

            var count = Math.Min(Math.Min(buffer.Length, Chunk), bytes.Length - _position);
            bytes.AsMemory(_position, count).CopyTo(buffer);
            _position += count;
            _reads++;
            owner.BytesRead += count;
            owner.AfterRead?.Invoke();
            return ValueTask.FromResult(count);
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
