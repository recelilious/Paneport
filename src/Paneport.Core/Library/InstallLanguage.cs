// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.Settings;

namespace Paneport.Core.Library;

// The language of a new install: the one of the app's settings, in Steam's words.
internal static class InstallLanguage
{
    internal static async Task<string> LoadAsync(ISettingsStore settings, ILog log, CancellationToken cancellationToken)
    {
        try
        {
            return SteamLanguages.NameFor((await settings.LoadAsync(cancellationToken).ConfigureAwait(false)).Locale);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            log.Write(LogLevel.Warning, nameof(InstallLanguage), $"Loading the settings failed with {exception.GetType().Name}.");
            return SteamLanguages.Fallback;
        }
    }
}
