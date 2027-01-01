// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Covers;
using Paneport.Core.Hosting;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Sessions;

namespace Paneport.Core;

/// <summary>
/// What the Library, Title details, Downloads and Settings pages need to show the Steam library of
/// stage M7.1 (<c>docs/design/library-and-downloads.md</c>). A head that has no Steam library
/// leaves <see cref="AppServices.SteamLibrary"/> null, and the pages look and behave as before.
/// </summary>
public sealed class SteamLibraryServices
{
    /// <summary>Collects the services.</summary>
    /// <param name="library">The Steam library, whose changes arrive on any thread.</param>
    /// <param name="dispatcher">Brings those changes to the UI thread.</param>
    /// <param name="compat">The compatibility database, or null where a title shows no rating.</param>
    /// <param name="time">The clock, which words such as "5 minutes ago" are measured on.</param>
    public SteamLibraryServices(ISteamLibrary library, IUiDispatcher dispatcher, CompatDatabase? compat, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(time);
        Library = library;
        Dispatcher = dispatcher;
        Compat = compat;
        Time = time;
    }

    /// <summary>Gets the Steam library.</summary>
    public ISteamLibrary Library { get; }

    /// <summary>Gets the dispatcher of the UI thread.</summary>
    public IUiDispatcher Dispatcher { get; }

    /// <summary>Gets the compatibility database, or null where a title shows no rating.</summary>
    public CompatDatabase? Compat { get; }

    /// <summary>Gets the clock.</summary>
    public TimeProvider Time { get; }

    /// <summary>Gets the covers of the titles, or null in a head that shows none.</summary>
    public CoverStore? Covers { get; init; }

    /// <summary>Gets the switch that keeps downloads to Wi-Fi, or null in a head that has none.</summary>
    public WifiOnlyDownloads? WifiOnly { get; init; }

    /// <summary>
    /// Gets the classifier of Steam titles (stage M7.2), or null in a head that does not classify
    /// them, such as the desktop's. A title's page then says so and offers no launch.
    /// </summary>
    public ISteamClassification? Classification { get; init; }

    /// <summary>
    /// Gets whether the head meant to classify Steam titles but could not make its classifier, so
    /// that a title's page says so instead of saying that this version does not classify them.
    /// </summary>
    public bool ClassificationFailed { get; init; }

    /// <summary>
    /// Gets the launch flow and what goes with it, or null in a head that starts no games. A Steam
    /// title starts only where both this and <see cref="Classification"/> are set.
    /// </summary>
    public GameServices? Games { get; init; }
}
