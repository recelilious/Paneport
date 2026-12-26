// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;

namespace Paneport.DeviceTest.NativePages;

// The user's defaults in memory, in which nothing is set, so that a picture shows nothing of the phone's.
internal sealed class SampleUserDefaultsStore : IUserDefaultsStore
{
    private UserDefaults _defaults = UserDefaults.Empty;

    public Task<UserDefaults> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(_defaults);

    public Task UpdateAsync(Func<UserDefaults, UserDefaults> change, CancellationToken cancellationToken)
    {
        _defaults = change(_defaults);
        return Task.CompletedTask;
    }
}
