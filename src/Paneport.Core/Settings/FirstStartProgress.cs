// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Settings;

/// <summary>How far the first start is.</summary>
public enum FirstStartProgress
{
    /// <summary>Its page was never shown.</summary>
    NotBegun,

    /// <summary>Its page came and was not ended, so it comes again.</summary>
    Begun,

    /// <summary>The player ended it.</summary>
    Done,
}
