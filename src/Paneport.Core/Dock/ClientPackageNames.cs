// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Dock;

// How the packages of a build write the names of their entries, for the record of a try. Nobody could
// know it before the first of Valve's packages was read on a phone.
internal sealed class ClientPackageNames
{
    internal int Entries { get; set; }

    // Those with a backslash in their name.
    internal int WithBackslash { get; set; }

    // Those in a folder that came in another spelling before.
    internal int Respelled { get; set; }

    // Files that came before with the same size and checksum.
    internal int Repeated { get; set; }

    internal string Describe() => string.Create(
        CultureInfo.InvariantCulture,
        $"Entries of the packages: {Entries}; with a backslash in the name {WithBackslash}, in another spelling {Respelled}, the same file again {Repeated}");
}
