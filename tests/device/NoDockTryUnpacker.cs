// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Dock;

namespace Paneport.DeviceTest;

// Stands in until the installer of S8.2.3, which unpacks a candidate, is merged.
internal sealed class NoDockTryUnpacker : IDockTryUnpacker
{
    public Task<DockTryUnpacking> UnpackAsync(ClientBuildPin build, string prefixFolder, CancellationToken cancellationToken) =>
        Task.FromResult(new DockTryUnpacking(null, "This test build cannot unpack the packages yet."));
}
