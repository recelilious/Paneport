// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;

namespace Paneport.Desktop.Fakes;

// Keeps the user's defaults for one run of the desktop head, as InMemorySettingsStore keeps the settings.
internal sealed class InMemoryUserDefaultsStore : IUserDefaultsStore
{
    private UserDefaults _defaults = UserDefaults.Empty;

    public Task<UserDefaults> LoadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Volatile.Read(ref _defaults));
    }

    public Task UpdateAsync(Func<UserDefaults, UserDefaults> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        cancellationToken.ThrowIfCancellationRequested();
        UserDefaults before;
        do
        {
            before = Volatile.Read(ref _defaults);
        }
        while (!ReferenceEquals(Interlocked.CompareExchange(ref _defaults, change(before), before), before));

        return Task.CompletedTask;
    }
}
