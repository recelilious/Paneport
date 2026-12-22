// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Logging;
using Paneport.Core.Security;

namespace Paneport.Core.Dock;

/// <summary>
/// The checks of a Dock title that change nothing: its architecture, the supported client build, the
/// sign-in and the packages (<c>docs/design/dock-host.md</c> section 4.1, steps 2 to 5). The title page
/// and the launch flow share it, so that they never disagree.
/// </summary>
public sealed class DockReadinessCheck
{
    private readonly ClientPinTable _table;
    private readonly ClientPackageDownloader _packages;
    private readonly ITokenStore _tokens;
    private readonly ILog _log;

    /// <summary>Creates the check.</summary>
    /// <param name="table">The pin table.</param>
    /// <param name="packages">Knows which packages are on storage.</param>
    /// <param name="tokens">Holds the saved sign-in.</param>
    /// <param name="log">The log.</param>
    public DockReadinessCheck(ClientPinTable table, ClientPackageDownloader packages, ITokenStore tokens, ILog log)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(log);
        _table = table;
        _packages = packages;
        _tokens = tokens;
        _log = log;
    }

    /// <summary>Checks a title whose verdict is Dock.</summary>
    /// <param name="settings">The title's effective settings.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The first refusal in the order of the checks, or that the title can start.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public async Task<DockReadiness> CheckAsync(EffectiveTitleSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        // An unknown architecture goes on: many titles have no known main program, and Valve's launch
        // option may start another one.
        if (settings.Architecture == TitleArchitecture.X86)
        {
            return new DockReadiness(settings.Drm?.SteamApi == true ? DockRefusal.ThirtyBitSteam : DockRefusal.ThirtyBit);
        }

        // Before the sign-in, so that nobody is asked to sign in for a game that cannot start then either.
        if (_table.Current is not { } build)
        {
            return DockReadiness.NotSupported;
        }

        try
        {
            if (await _tokens.ReadAsync(cancellationToken).ConfigureAwait(false) is null)
            {
                return new DockReadiness(DockRefusal.NotSignedIn, build.Id);
            }

            var missing = _packages.FindMissing(build.Id);
            return missing.Count > 0
                ? new DockReadiness(DockRefusal.PackagesMissing, build.Id, missing.Sum(package => package.Size))
                : new DockReadiness(null, build.Id);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Write(LogLevel.Warning, nameof(DockReadinessCheck), $"Checking a Dock title failed with {exception.GetType().Name}.");
            return new DockReadiness(DockRefusal.CheckFailed, build.Id);
        }
    }
}
