// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

/// <summary>
/// The manifests of a download describe something that must not be written. The message is in
/// plain words and names no path, key or code.
/// </summary>
public sealed class DownloadRefusedException : Exception
{
    /// <summary>Creates the exception for a path that is not allowed.</summary>
    public DownloadRefusedException()
        : this(DownloadRefusal.UnsafePath)
    {
    }

    /// <summary>Creates the exception for a path that is not allowed.</summary>
    /// <param name="message">What went wrong.</param>
    public DownloadRefusedException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception for a path that is not allowed.</summary>
    /// <param name="message">What went wrong.</param>
    /// <param name="innerException">The failure behind it, whose message is never shown.</param>
    public DownloadRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="reason">Why the content is refused.</param>
    public DownloadRefusedException(DownloadRefusal reason)
        : base(TextOf(reason))
    {
        Reason = reason;
    }

    /// <summary>Gets why the content is refused.</summary>
    public DownloadRefusal Reason { get; }

    private static string TextOf(DownloadRefusal reason) => reason switch
    {
        DownloadRefusal.UnsafePath => "The content names a file in a way that is not allowed.",
        DownloadRefusal.PathConflict => "The content uses one name for both a file and a folder.",
        DownloadRefusal.BadChunkLayout => "The content describes the parts of a file in a way that cannot be right.",
        DownloadRefusal.ChunkTooLarge => "The content has a part that is larger than allowed.",
        DownloadRefusal.PathTooLong => "The content has a file name that is too long for this device.",
        _ => "The content is larger than this device can handle.",
    };
}
