// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Jit;

namespace Paneport.Core.About;

/// <summary>
/// What the About section and the open-source licenses screen read. Each app head provides its own:
/// the iOS head the bundle's version and notices, the desktop head a placeholder.
/// </summary>
/// <param name="Version">The app's version.</param>
/// <param name="Notices">The notices, or null where the build carries none, as on the desktop, which shows a placeholder.</param>
/// <param name="Opener">Opens the source link, or null where nothing can.</param>
public sealed record AboutSources(AppVersion Version, INoticeSource? Notices, IUrlOpener? Opener)
{
    /// <summary>Gets sources that know no version and carry no notices.</summary>
    public static AboutSources None { get; } = new(AppVersion.Unknown, null, null);
}
