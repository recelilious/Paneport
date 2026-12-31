// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// The steps of the commit, in the order in which they run. A test stops the run before one of them,
// which is how it plays an app that was ended at that point.
internal enum CommitStep
{
    MoveFiles,
    ApplyUpdate,
    ReplaceManifests,
    SteamFacts,
    AppManifest,
    DeleteDownload,
}
