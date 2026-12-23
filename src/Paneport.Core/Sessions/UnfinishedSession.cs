// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>
/// A session of an earlier run whose record stops without an end while the app was in front. The
/// record does not say why.
/// </summary>
/// <param name="FootprintMiB">The memory footprint of the last reading, or null without a reading.</param>
/// <param name="LimitMiB">The memory limit of the last reading, or null without a reading.</param>
public sealed record UnfinishedSession(long? FootprintMiB, long? LimitMiB);
