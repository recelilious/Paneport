// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

/// <summary>
/// How far a title is installed on the device (C-0007 section 4).
/// </summary>
public enum InstallStatus
{
    /// <summary>The title is in the library, but none of its files are on the device.</summary>
    NotInstalled,

    /// <summary>The title's download waits for its turn in the queue.</summary>
    Queued,

    /// <summary>The title's files are being downloaded.</summary>
    Downloading,

    /// <summary>
    /// The title's download was stopped by the user or by iOS. What was written is kept, and the
    /// download goes on when the user resumes it.
    /// </summary>
    Paused,

    /// <summary>
    /// The title's download was stopped by an error that a retry alone does not cure. What was
    /// written is kept.
    /// </summary>
    Failed,

    /// <summary>The title is installed and up to date.</summary>
    Installed,

    /// <summary>
    /// The title is installed, but an update is pending. The title launches only after the update
    /// has finished (C-0007 section 4).
    /// </summary>
    UpdatePending,
}
