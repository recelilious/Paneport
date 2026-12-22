// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

/// <summary>Stands in where nothing can unpack Valve's client. It lets no session start.</summary>
public sealed class NoDockClientPreparer : IDockClientPreparer
{
    /// <inheritdoc />
    public Task<DockClientOutcome> PrepareAsync(string buildId, string prefixFolder, CancellationToken cancellationToken) =>
        Task.FromResult(DockClientOutcome.Failed);
}
