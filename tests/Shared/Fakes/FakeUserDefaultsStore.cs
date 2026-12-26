// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;

namespace Paneport.Tests.Fakes;

// The user's defaults in memory, which counts saves and fails them when a test sets a failure. A test
// can hold a load or a save open with a gate; a held one honors its cancellation token.
internal sealed class FakeUserDefaultsStore : IUserDefaultsStore
{
    public UserDefaults Saved { get; set; } = UserDefaults.Empty;

    public int SaveCount { get; private set; }

    public Exception? SaveFailure { get; set; }

    public TaskCompletionSource? LoadGate { get; set; }

    public TaskCompletionSource? SaveGate { get; set; }

    public async Task<UserDefaults> LoadAsync(CancellationToken cancellationToken)
    {
        if (LoadGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Saved;
    }

    public async Task UpdateAsync(Func<UserDefaults, UserDefaults> change, CancellationToken cancellationToken)
    {
        if (SaveGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (SaveFailure is not null)
        {
            throw SaveFailure;
        }

        Saved = change(Saved);
        SaveCount++;
    }
}
