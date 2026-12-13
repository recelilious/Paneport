// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;

namespace Paneport.Core.Downloads;

// The wait of a fetch that has no connection (section 10): until the session is logged on again,
// or 30 seconds when it stands. All waiting goes through the clock. The sink hears of the wait only
// once it has begun, so that what a page shows is what the fetch does.
internal sealed class SteamWait(ISteamService steam, TimeProvider time, IRunSink sink)
{
    private static readonly TimeSpan s_whenConnected = TimeSpan.FromSeconds(30);

    // True when the session is logged on now, so that a failure of the servers is not for want of a
    // connection.
    internal bool IsLoggedOn => steam.Status.State == SteamSessionState.LoggedOn;

    internal async Task WaitAsync(CancellationToken cancellationToken)
    {
        var loggedOn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void onStatus(object? sender, EventArgs e)
        {
            if (steam.Status.State == SteamSessionState.LoggedOn)
            {
                loggedOn.TrySetResult();
            }
        }

        // Subscribing first, so that a logon between the check and the wait is not lost.
        steam.StatusChanged += onStatus;
        try
        {
            var connected = steam.Status.State == SteamSessionState.LoggedOn;
            sink.Waiting(1);
            try
            {
                if (connected)
                {
                    await Task.Delay(s_whenConnected, time, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await loggedOn.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                }
            }
            finally
            {
                sink.Waiting(-1);
            }
        }
        finally
        {
            steam.StatusChanged -= onStatus;
        }
    }
}
