// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// What counts as a program. Every program and library that Windows loads starts with the same two
// letters, whatever its name, and a name that ends in .dll or .exe is one that is looked for.
internal static class ClientProgram
{
    internal const int StartLength = 2;

    internal static bool IsStart(ReadOnlySpan<byte> start) => start.SequenceEqual("MZ"u8);

    internal static bool HasName(string path) =>
        path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
}
