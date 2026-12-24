// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>Where the search looks.</summary>
public enum ShelfScope
{
    /// <summary>Every title.</summary>
    All,

    /// <summary>The titles on the phone.</summary>
    OnDevice,

    /// <summary>The titles that are not downloaded.</summary>
    NotDownloaded,
}
