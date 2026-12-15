// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Launch;

namespace Paneport.Core.Tests.Launch;

// A Steam side of a launch for the controller's tests of stage M7.2: the preparation a test sets.
internal sealed class FakeSteamLaunchSource : ISteamLaunchSource
{
    public SteamLaunchPreparation? Preparation { get; set; }

    public int Prepares { get; private set; }

    public Task<SteamLaunchPreparation> PrepareAsync(uint appId, CancellationToken cancellationToken)
    {
        Prepares++;
        return Task.FromResult(Preparation ?? throw new InvalidOperationException("No preparation is set."));
    }
}
