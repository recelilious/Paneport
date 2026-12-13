// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// How a download run ended when nothing cancelled it.
internal sealed record DownloadOutcome(bool Succeeded, DownloadStopReason Reason, string? Message)
{
    internal static DownloadOutcome Finished { get; } = new(true, DownloadStopReason.None, null);

    internal static DownloadOutcome Failed(DownloadStopReason reason, string message) => new(false, reason, message);
}
