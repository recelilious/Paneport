// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;

namespace Paneport.Core.Downloads;

// What happens when a request for content goes wrong (section 10). One instance serves all the
// fetches of a run. A wait never holds up the others: each fetch waits on its own, and only the
// number of waiting fetches is reported.
internal sealed class ContentRetry(SteamWait steamWait, TimeProvider time, ILog log)
{
    // After this many rounds of attempts in a row in which every server refused the content while
    // the session was logged on, Steam has dropped it for good.
    internal const int RefusedRounds = 3;

    private const int ServerAttempts = 5;
    private const int RejectedAttempts = 3;
    private const string LogSource = nameof(ContentRetry);

    private static readonly TimeSpan[] s_waits =
    [
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(4),
        TimeSpan.FromSeconds(8),
    ];

    // True when the session is logged on now.
    internal bool IsLoggedOn => steamWait.IsLoggedOn;

    // Runs a request until it gives a result that passes the check. A request for a manifest
    // gives up with ContentGaveUp where a request for a chunk fails or waits for Steam, so that the
    // run can try the manifests that Steam gives now.
    internal async Task<T> RunAsync<T>(
        Func<CancellationToken, Task<T>> request,
        Func<T, bool> isGood,
        bool forManifest,
        CancellationToken cancellationToken)
    {
        var serverFailures = 0;
        var rejected = 0;
        var refusedRounds = 0;
        var roundRefused = true;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DepotContentFailure failure;
            try
            {
                var task = request(cancellationToken);

                // A source that ignores its cancellation must not hold the run: the result of a
                // task that is given up is dropped, and its failure is looked at by nobody.
                _ = task.ContinueWith(static t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                var result = await task.WaitAsync(cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (isGood(result))
                {
                    return result;
                }

                failure = DepotContentFailure.Rejected;
            }
            catch (DepotContentException exception)
            {
                failure = exception.Failure;
            }

            switch (failure)
            {
                case DepotContentFailure.Rejected:
                    if (++rejected >= RejectedAttempts)
                    {
                        throw new RunFailure(DownloadStopReason.DamagedData, DownloadTexts.DamagedData);
                    }

                    break;
                case DepotContentFailure.NotGranted:
                    throw forManifest
                        ? new ContentGaveUp(failure)
                        : new RunFailure(DownloadStopReason.NoAccess, DownloadTexts.NoAccess);
                case DepotContentFailure.Offline:
                    await WaitForSteamAsync(cancellationToken).ConfigureAwait(false);
                    break;
                default:
                    roundRefused &= failure == DepotContentFailure.Refused;
                    serverFailures++;
                    if (serverFailures >= ServerAttempts)
                    {
                        if (forManifest)
                        {
                            throw new ContentGaveUp(roundRefused ? DepotContentFailure.Refused : DepotContentFailure.ServersFailed);
                        }

                        // A round that the servers refused with the session logged on counts; the
                        // fifth refused one in a row ends the download. Any other round starts the
                        // count again, and a refusal never ends a download for want of a connection.
                        refusedRounds = roundRefused && IsLoggedOn ? refusedRounds + 1 : 0;
                        if (refusedRounds >= RefusedRounds)
                        {
                            log.Write(LogLevel.Warning, LogSource, "Every server refused a chunk in three rounds.");
                            throw new RunFailure(DownloadStopReason.ContentGone, DownloadTexts.ContentGone);
                        }

                        serverFailures = 0;
                        roundRefused = true;
                        await WaitForSteamAsync(cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        await Task.Delay(s_waits[serverFailures - 1], time, cancellationToken).ConfigureAwait(false);
                    }

                    break;
            }
        }
    }

    internal async Task WaitForSteamAsync(CancellationToken cancellationToken)
    {
        log.Write(LogLevel.Debug, LogSource, "A fetch waits for Steam.");
        await steamWait.WaitAsync(cancellationToken).ConfigureAwait(false);
    }
}
