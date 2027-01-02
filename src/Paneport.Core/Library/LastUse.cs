// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;

namespace Paneport.Core.Library;

/// <summary>When a title was last used (<c>docs/design/native-pages.md</c> section 7).</summary>
/// <param name="Played">When a session of it last started, or null when none did.</param>
/// <param name="Arrived">When it came onto the phone, or null when that is not known.</param>
public readonly record struct LastUse(DateTimeOffset? Played, DateTimeOffset? Arrived)
{
    /// <summary>
    /// Gets whether the title was played before <see cref="Arrived"/>, so that the clock was wrong at one of the two.
    /// </summary>
    public bool ArrivedIsUncertain { get; init; }

    /// <summary>
    /// Gets the Windows files in which a program ran that was removed, or null. Its saves in them stay, so it gets
    /// the same ones when it comes back (docs/design/compat-db.md section 4).
    /// </summary>
    public PrefixMode? Prefix { get; init; }

    /// <summary>Gets the later of the two times, by which the shelf orders what is on the phone.</summary>
    public DateTimeOffset? Latest => Played is null || Arrived > Played ? Arrived : Played;
}
