// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Logging;

namespace Paneport.Core.Library;

/// <summary>
/// The titles of the whole library: the ones that the user imported and the Steam titles of
/// <see cref="ISteamLibrary"/>, owned and installed. A Steam title that is not installed is listed
/// too, with the launch path that the compatibility database gives it.
/// </summary>
public sealed class TitleLibrary : ILibraryService
{
    private readonly ILibraryService _imported;
    private readonly ISteamLibrary _steam;
    private readonly CompatDatabase _compat;
    private readonly ILog _log;

    /// <summary>Creates the library.</summary>
    /// <param name="imported">The library of imported titles.</param>
    /// <param name="steam">The Steam library, whose latest state lists the Steam titles.</param>
    /// <param name="compat">The compatibility database, which decides the launch path.</param>
    /// <param name="log">The log.</param>
    public TitleLibrary(ILibraryService imported, ISteamLibrary steam, CompatDatabase compat, ILog log)
    {
        ArgumentNullException.ThrowIfNull(imported);
        ArgumentNullException.ThrowIfNull(steam);
        ArgumentNullException.ThrowIfNull(compat);
        ArgumentNullException.ThrowIfNull(log);
        _imported = imported;
        _steam = steam;
        _compat = compat;
        _log = log;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Title>> GetTitlesAsync(CancellationToken cancellationToken)
    {
        var titles = new List<Title>(await _imported.GetTitlesAsync(cancellationToken).ConfigureAwait(false));
        foreach (var steamTitle in _steam.State.Titles)
        {
            titles.Add(await TitleOfAsync(steamTitle, cancellationToken).ConfigureAwait(false));
        }

        return titles;
    }

    private async Task<Title> TitleOfAsync(SteamTitle steamTitle, CancellationToken cancellationToken)
    {
        var path = LaunchPath.Unclassified;
        try
        {
            var loaded = await _compat.LoadAsync(steamTitle.Id, cancellationToken).ConfigureAwait(false);
            path = loaded.Effective.Launch switch
            {
                LaunchDecision.Direct => LaunchPath.Direct,
                LaunchDecision.Dock => LaunchPath.Dock,
                _ => LaunchPath.Unclassified,
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, nameof(TitleLibrary), $"A title's compatibility entry could not be read ({exception.GetType().Name}).");
        }

        return new Title(
            steamTitle.Id,
            string.IsNullOrWhiteSpace(steamTitle.Name) ? LibraryTexts.UnnamedApp(steamTitle.AppId) : steamTitle.Name,
            steamTitle.Install,
            path);
    }
}
