// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Receiving;

/// <summary>A file of the browser's page, as the server gives it out.</summary>
/// <param name="Bytes">Its content.</param>
/// <param name="ContentType">The value of its Content-Type header.</param>
internal sealed record PageFile(ReadOnlyMemory<byte> Bytes, string ContentType);
