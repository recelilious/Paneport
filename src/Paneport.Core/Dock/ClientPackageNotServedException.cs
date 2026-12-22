// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>The update server answered that it does not have a package (HTTP 404 or 410).</summary>
public sealed class ClientPackageNotServedException : IOException
{
    /// <summary>Creates the exception.</summary>
    public ClientPackageNotServedException()
        : base("The server does not have the package.")
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">What went wrong, without a path.</param>
    public ClientPackageNotServedException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and its cause.</summary>
    /// <param name="message">What went wrong, without a path.</param>
    /// <param name="innerException">The cause.</param>
    public ClientPackageNotServedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
