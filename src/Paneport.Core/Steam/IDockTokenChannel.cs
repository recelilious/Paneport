// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>
/// Carries the Steam token to the native host, which keeps it in memory for the Dock host to take once
/// (C-0005 section 2; <c>docs/design/dock-host.md</c> section 5). S8.2.4 implements it.
/// </summary>
public interface IDockTokenChannel
{
    /// <summary>Gives the host a token, in place of any before it. It has to come before the session starts.</summary>
    /// <param name="token">The token's UTF-8 bytes, valid during the call only.</param>
    /// <returns>True when the host keeps it; false when there is no Dock host to give it to.</returns>
    bool SetToken(ReadOnlyMemory<byte> token);

    /// <summary>Makes the host overwrite a token that nobody took. It never throws.</summary>
    void Clear();
}
