// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// A step of the Steam service that could not run, with a message that names no secret, no path
/// and no personal data, so that a page may show it.
/// </summary>
public sealed class SteamStepException : Exception
{
    private readonly string? _english;

    /// <summary>Gets the message in English, for a log line, which stays English.</summary>
    public string EnglishMessage => _english ?? Message;

    /// <summary>Creates the exception with a message from the table of texts, which it keeps in English too.</summary>
    /// <param name="message">Makes what went wrong, naming no secret.</param>
    /// <param name="innerException">The failure, whose message is never shown, or null.</param>
    /// <returns>The exception.</returns>
    public static SteamStepException Of(Func<string> message, Exception? innerException = null)
    {
        ArgumentNullException.ThrowIfNull(message);
        return new SteamStepException(message(), UiLanguage.InEnglish(message), innerException);
    }

    /// <summary>Creates the exception with a generic message.</summary>
    public SteamStepException()
        : base("The Steam step could not run.")
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="message">What went wrong, naming no secret.</param>
    public SteamStepException(string message)
        : base(message)
    {
    }

    private SteamStepException(string message, string english, Exception? innerException)
        : base(message, innerException) => _english = english;

    /// <summary>Creates the exception with the failure that caused it.</summary>
    /// <param name="message">What went wrong, naming no secret.</param>
    /// <param name="innerException">The failure, whose message is never shown.</param>
    public SteamStepException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
