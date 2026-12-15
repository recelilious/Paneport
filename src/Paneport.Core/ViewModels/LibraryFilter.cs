// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels;

/// <summary>Which titles the Library page lists besides the imported ones.</summary>
public enum LibraryFilter
{
    /// <summary>Games, demos, betas, applications and titles of a type that is not known.</summary>
    Games,

    /// <summary>Titles whose files are on the device.</summary>
    Installed,

    /// <summary>Every title, tools, music and videos included.</summary>
    Everything,
}
