// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Covers;

namespace Paneport.Tests.Fakes;

// The source of covers that a test sets up: it records each request and answers with what the test gives it, a
// small made-up JPEG unless the test sets another answer.
internal sealed class FakeCoverSource : ICoverSource
{
    private readonly Lock _lock = new();
    private readonly List<(uint AppId, string File, int Limit)> _requests = [];

    public Func<uint, CancellationToken, Task<byte[]?>> Answer { get; set; } =
        static (_, _) => Task.FromResult<byte[]?>(Picture());

    public IReadOnlyList<(uint AppId, string File, int Limit)> Requests
    {
        get
        {
            lock (_lock)
            {
                return [.. _requests];
            }
        }
    }

    // Bytes that start as a JPEG does.
    public static byte[] Picture(int length = 100)
    {
        var bytes = new byte[length];
        bytes[0] = 0xFF;
        bytes[1] = 0xD8;
        bytes[2] = 0xFF;
        return bytes;
    }

    public Task<byte[]?> LoadAsync(uint appId, string file, int limit, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            _requests.Add((appId, file, limit));
        }

        return Answer(appId, cancellationToken);
    }
}
