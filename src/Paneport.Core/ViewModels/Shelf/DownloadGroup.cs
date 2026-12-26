// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>The groups of the Downloads page, in their order.</summary>
public enum DownloadGroupKind
{
    /// <summary>The download that runs.</summary>
    Running,

    /// <summary>The downloads that wait for their turn.</summary>
    Next,

    /// <summary>The paused and the failed downloads.</summary>
    Stopped,

    /// <summary>The updates that are known and not started.</summary>
    Updates,
}

/// <summary>A group of the Downloads page.</summary>
/// <param name="Kind">Which group it is.</param>
/// <param name="Title">The heading, which may be empty.</param>
/// <param name="Rows">The rows.</param>
/// <param name="Footer">The sentence under the rows, or an empty text.</param>
public sealed record DownloadGroup(
    DownloadGroupKind Kind, string Title, IReadOnlyList<DownloadItemViewModel> Rows, string Footer = "");
