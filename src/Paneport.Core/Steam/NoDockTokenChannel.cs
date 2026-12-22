// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>The channel of a build that runs no Dock host: it keeps nothing.</summary>
public sealed class NoDockTokenChannel : IDockTokenChannel
{
    /// <summary>Keeps nothing.</summary>
    /// <param name="token">Not read.</param>
    /// <returns>False.</returns>
    public bool SetToken(ReadOnlyMemory<byte> token) => false;

    /// <summary>Does nothing.</summary>
    public void Clear()
    {
    }
}
