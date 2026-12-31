// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// What a package says about the content of a file, by which two entries of one path are compared.
internal readonly record struct ClientFileContent(long Size, uint Crc32);
