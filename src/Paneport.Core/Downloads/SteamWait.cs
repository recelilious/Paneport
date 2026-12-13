// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;

namespace Paneport.Core.Downloads;

// The wait of a fetch that has no connection (section 10): until the session is logged on again,
// or 30 seconds when it stands. All waiting goes through the clock.
internal sealed class SteamWait(ISteamService steam, TimeProvider time)
{
    private static readonly TimeSpan s_whenConnected = TimeSpan.FromSeconds(30);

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
            if (steam.Status.State == SteamSessionState.LoggedOn)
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
            steam.StatusChanged -= onStatus;
        }
    }
}
