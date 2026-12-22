// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>The plain reasons for a refusal, which hold no local path.</summary>
public static class ClientPackageTexts
{
    /// <summary>Describes a refusal.</summary>
    /// <param name="refusal">The refusal.</param>
    /// <returns>A sentence.</returns>
    public static string Describe(ClientPackageRefusal refusal) => refusal switch
    {
        ClientPackageRefusal.NoSupportedBuild => "No supported Steam client build: this app version pins none.",
        ClientPackageRefusal.UnknownBuild => "This Steam client build is not supported: it is not pinned.",
        ClientPackageRefusal.UnknownFile => "This file is not pinned for the Steam client build.",
        ClientPackageRefusal.SizeMismatch => "The file's size differs from its pin.",
        ClientPackageRefusal.HashMismatch => "The file's SHA-256 differs from its pin.",
        ClientPackageRefusal.TransferFailed => "The file could not be fetched or stored.",
        ClientPackageRefusal.NotServed => "The server does not have the file.",
        _ => "The file was refused.",
    };
}
