// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;

namespace Paneport.Core.Library;

// A depot that an install takes, with its size when the app's information gives one.
internal sealed record ChosenDepot(DepotVersion Version, ulong? Size);
