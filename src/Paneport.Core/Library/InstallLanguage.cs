// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Logging;
using Paneport.Core.Settings;

namespace Paneport.Core.Library;

// The language of an install in Steam's words: the title's effective one, or the user's default where no
// title is meant.
internal static class InstallLanguage
{
    internal static async Task<string> LoadAsync(
        CompatDatabase compat, uint? appId, ILog log, CancellationToken cancellationToken)
    {
        try
        {
            var play = appId is { } title
                ? (await compat.LoadAsync(TitleId.Steam(title), cancellationToken).ConfigureAwait(false)).Effective.Play
                : (await compat.LoadUserDefaultsAsync(cancellationToken).ConfigureAwait(false)).Play;
            return SteamLanguages.NameFor(play?.Locale ?? AppSettings.Default.Locale);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            log.Write(LogLevel.Warning, nameof(InstallLanguage), $"Loading the language failed with {exception.GetType().Name}.");
            return SteamLanguages.Fallback;
        }
    }
}
