// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Steam;

/// <summary>Stands in where no native host takes a token. It keeps nothing, so no Dock session starts.</summary>
public sealed class NoDockTokenChannel : IDockTokenChannel
{
    /// <inheritdoc />
    public bool SetToken(ReadOnlyMemory<byte> token) => false;

    /// <inheritdoc />
    public void Clear()
    {
    }
}
