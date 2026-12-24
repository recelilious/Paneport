// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>A tab of the frame.</summary>
/// <param name="Kind">Which tab.</param>
/// <param name="Pages">Its pages.</param>
public sealed record FrameTab(FrameTabKind Kind, PageStack Pages)
{
    /// <summary>Gets the tab's name.</summary>
    public string Title => Kind switch
    {
        FrameTabKind.Library => LibraryTexts.Header,
        FrameTabKind.Downloads => DownloadTexts.Header,
        FrameTabKind.Files => ShelfTexts.Files,
        FrameTabKind.Settings => SettingsTexts.Header,
        _ => ShelfTexts.Search,
    };
}
