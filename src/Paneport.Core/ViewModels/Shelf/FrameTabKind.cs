// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>The tabs of the frame, in order.</summary>
public enum FrameTabKind
{
    /// <summary>The shelf.</summary>
    Library,

    /// <summary>The downloads.</summary>
    Downloads,

    /// <summary>The file manager.</summary>
    Files,

    /// <summary>The settings.</summary>
    Settings,

    /// <summary>The search, which iOS sets apart from the others.</summary>
    Search,
}
