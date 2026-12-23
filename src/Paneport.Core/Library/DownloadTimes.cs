// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

/// <summary>
/// When a title's install or update was asked for and when its files stood in the library, pauses
/// included (docs/design/library-and-downloads.md section 8).
/// </summary>
/// <param name="StartedUtc">When the download went into the queue.</param>
/// <param name="FinishedUtc">When its files were in the library.</param>
public sealed record DownloadTimes(DateTimeOffset StartedUtc, DateTimeOffset FinishedUtc);
