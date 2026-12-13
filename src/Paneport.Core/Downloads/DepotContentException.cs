// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

/// <summary>
/// Depot content that could not be had. Its message names no key, code, token, path or server.
/// </summary>
public sealed class DepotContentException : Exception
{
    /// <summary>Creates the exception for servers that failed.</summary>
    public DepotContentException()
        : this(DepotContentFailure.ServersFailed)
    {
    }

    /// <summary>Creates the exception for servers that failed.</summary>
    /// <param name="message">What went wrong.</param>
    public DepotContentException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception for servers that failed.</summary>
    /// <param name="message">What went wrong.</param>
    /// <param name="innerException">The failure, whose message is never shown.</param>
    public DepotContentException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="failure">Why the content could not be had.</param>
    /// <param name="innerException">The failure behind it, whose message is never shown.</param>
    public DepotContentException(DepotContentFailure failure, Exception? innerException = null)
        : base($"The depot content could not be had: {failure}.", innerException)
    {
        Failure = failure;
    }

    /// <summary>Gets why the content could not be had.</summary>
    public DepotContentFailure Failure { get; } = DepotContentFailure.ServersFailed;
}
