// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>What a client build put into a prefix, as the kept list and the unpacked library say it.</summary>
/// <param name="Unpacked">The size and SHA-256 of the library and the SHA-256 of the kept list. For a candidate they are the values that its pins would need.</param>
/// <param name="LibraryPackage">The file name of the package that held the library.</param>
/// <param name="Paths">The path of every file that the installer put into the client folder, relative to it and with <c>/</c> between names, its own marker included, in ordinal order. The names are spelled as in the packages; a folder that was there before keeps its own case.</param>
public sealed record ClientInstallObservation(ClientUnpackedPins Unpacked, string LibraryPackage, IReadOnlyList<string> Paths);
