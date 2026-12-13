// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// A failure inside a download run that ends it with a reason and a text for the page. The text
// names no path, key or code, so it may be shown as it is.
internal sealed class RunFailure : Exception
{
    internal RunFailure(DownloadStopReason reason, string message)
        : base(message)
    {
        Reason = reason;
    }

    internal DownloadStopReason Reason { get; }
}
