// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// Where an installed file holds a chunk that an update needs again.
internal readonly record struct InstalledPlace(string Path, long Offset);
