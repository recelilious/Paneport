// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Settings;

namespace Paneport.Tests.Fakes;

// A settings store in memory that counts saves, and fails them when a test sets a failure. A
// test can hold a load or a save open with a gate, as a store on disk would take its time; a
// held load or save honors its cancellation token.
internal sealed class FakeSettingsStore : ISettingsStore
{
    public AppSettings? Saved { get; set; }

    public int SaveCount { get; private set; }

    public Exception? SaveFailure { get; set; }

    public TaskCompletionSource? LoadGate { get; set; }

    // How many loads work before every further one fails.
    public int LoadsBeforeFailure { get; set; } = int.MaxValue;

    // Runs at the end of each load that works, right before its caller goes on.
    public Action? Loaded { get; set; }

    private int _loads;

    public TaskCompletionSource? SaveGate { get; set; }

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken)
    {
        if (LoadGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (++_loads > LoadsBeforeFailure)
        {
            throw new IOException();
        }

        Loaded?.Invoke();
        return Saved ?? AppSettings.Default;
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken)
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

        Saved = settings;
        SaveCount++;
    }

    // Held, failed and counted as a save is, and the change applies to what is saved when it goes on.
    public async Task UpdateAsync(Func<AppSettings, AppSettings> change, CancellationToken cancellationToken)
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

        Saved = change(Saved ?? AppSettings.Default);
        SaveCount++;
    }
}
