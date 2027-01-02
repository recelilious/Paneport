// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels;

/// <summary>Where the page that unpacks a zip stands.</summary>
public enum UnzipStep
{
    /// <summary>The zip is looked through.</summary>
    Reading,

    /// <summary>It can be unpacked.</summary>
    Ready,

    /// <summary>The phone has too little free space for its contents.</summary>
    NoRoom,

    /// <summary>It is being unpacked.</summary>
    Unpacking,

    /// <summary>It cannot be unpacked, or that failed.</summary>
    Refused,
}
