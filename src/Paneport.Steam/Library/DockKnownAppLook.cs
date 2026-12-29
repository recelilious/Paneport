// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.Steam;
using Paneport.Steam.Ports;

namespace Paneport.Steam.Library;

// What the service says of app 7, which the third round asks Valve's client about too
// (docs/design/dock-host.md section 7.7). That the record's name and app are right is not verified,
// so a question that fails, or an answer that does not confirm them, only leaves the comparison
// out.
internal sealed class DockKnownAppLook(SteamLibrarySource library, ISteamApps apps, ILog log) : IDockKnownApp
{
    public const uint AppId = 7;
    public const string Name = "Steam Client";

    private const string LogSource = "SteamLibrary";

    public async Task<DockKnownApp> LookAsync(CancellationToken cancellationToken) => new(
        await AskAsync(() => library.HasAppAsync(AppId, cancellationToken), cancellationToken).ConfigureAwait(false),
        await AskAsync(() => HasNameAsync(cancellationToken), cancellationToken).ConfigureAwait(false));

    private async Task<bool?> HasNameAsync(CancellationToken cancellationToken)
    {
        var token = await apps.GetAppAccessTokenAsync(AppId, cancellationToken).ConfigureAwait(false);
        var node = await apps.GetAppInfoAsync(AppId, token, cancellationToken).ConfigureAwait(false);
        return node?["common"]?["name"]?.Value is { } name ? name == Name : null;
    }

    private async Task<bool?> AskAsync(Func<Task<bool?>> ask, CancellationToken cancellationToken)
    {
        try
        {
            return await ask().ConfigureAwait(false);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The type alone: a message can name what Steam sent.
            log.Write(LogLevel.Warning, LogSource, $"Looking at an app for the Dock test failed with {exception.GetType().Name}.");
            return null;
        }
    }
}
