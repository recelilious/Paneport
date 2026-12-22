// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>Why a client package is refused. Every refusal fails closed (C-0007 section 6).</summary>
public enum ClientPackageRefusal
{
    /// <summary>The pin table holds no build, or could not be loaded.</summary>
    NoSupportedBuild,

    /// <summary>The build is not in the pin table.</summary>
    UnknownBuild,

    /// <summary>The file is not pinned in that build.</summary>
    UnknownFile,

    /// <summary>The size differs from the pinned size.</summary>
    SizeMismatch,

    /// <summary>The SHA-256 differs from the pinned hash.</summary>
    HashMismatch,

    /// <summary>The package could not be fetched or stored, so nothing was verified.</summary>
    TransferFailed,

    /// <summary>The update server answered that it does not have the package any more.</summary>
    NotServed,
}
