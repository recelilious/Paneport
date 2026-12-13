// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.ExceptionServices;

namespace Paneport.Core.Downloads;

// Fetches the missing chunks of a plan with six workers (section 10), checks each one and writes it
// to its places. For an update, a chunk that an installed file has is copied from there first. A
// chunk is never written once the run was cancelled, also when a source returns late.
internal sealed class ChunkFetcher
{
    internal const int Workers = 6;

    private readonly IDepotContentSource _content;
    private readonly IReadOnlyList<DepotVersion> _depots;
    private readonly ContentRetry _retry;
    private readonly IRunSink _sink;

    internal ChunkFetcher(IDepotContentSource content, IReadOnlyList<DepotVersion> depots, ContentRetry retry, IRunSink sink)
    {
        _content = content;
        _depots = depots;
        _retry = retry;
        _sink = sink;
    }

    // Returns when every listed chunk is written, and throws when the workers end without that and
    // nobody cancelled them. The first failure of a worker stops the others.
    internal async Task FetchAsync(
        StagedFiles staged,
        InstallPlan plan,
        IReadOnlyList<int> indexes,
        InstalledContent? installed,
        CancellationToken cancellationToken)
    {
        if (indexes.Count == 0)
        {
            return;
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var next = -1;
        var workers = new Task[Math.Min(Workers, indexes.Count)];
        for (var i = 0; i < workers.Length; i++)
        {
            workers[i] = Task.Run(
                async () =>
                {
                    try
                    {
                        int at;
                        while ((at = Interlocked.Increment(ref next)) < indexes.Count)
                        {
                            await FetchOneAsync(staged, plan, indexes[at], installed, stop.Token).ConfigureAwait(false);
                        }
                    }
                    catch
                    {
                        await stop.CancelAsync().ConfigureAwait(false);
                        throw;
                    }
                },
                CancellationToken.None);
        }

        try
        {
            await Task.WhenAll(workers).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Every worker's own result is read below.
        }

        cancellationToken.ThrowIfCancellationRequested();
        foreach (var worker in workers)
        {
            if (worker.Exception is { } aggregate && aggregate.InnerExceptions.FirstOrDefault(static e => e is not OperationCanceledException) is { } failure)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        // Workers that all ended with a cancellation that the caller did not ask for leave chunks
        // missing; that is a failure, and not a run that went well.
        if (indexes.Any(index => !staged.IsWritten(index)))
        {
            throw new RunFailure(DownloadStopReason.Other, DownloadTexts.Other);
        }
    }

    private async Task FetchOneAsync(StagedFiles staged, InstallPlan plan, int index, InstalledContent? installed, CancellationToken cancellationToken)
    {
        var chunk = plan.Chunks[index];
        if (installed is not null && installed.TryReadChunk(chunk, out var local))
        {
            cancellationToken.ThrowIfCancellationRequested();
            staged.WriteChunk(index, local);
            _sink.Written(() => staged.WrittenBytes);
            return;
        }

        var depot = _depots[chunk.DepotIndex];
        var content = await _retry.RunAsync(
            token => _content.GetChunkAsync(depot, chunk.Chunk, token),
            memory => ChunkVerifier.Check(chunk.Chunk, memory.Span) == ChunkCheck.Matches,
            forManifest: false,
            cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        staged.WriteChunk(index, content.Span);
        _sink.Fetched((long)chunk.Length * chunk.Places.Count);
        _sink.Written(() => staged.WrittenBytes);
    }
}
