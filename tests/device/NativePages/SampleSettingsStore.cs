// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Settings;

namespace Paneport.DeviceTest.NativePages;

// Settings in memory, which start as the picture needs them.
internal sealed class SampleSettingsStore(AppSettings start) : ISettingsStore
{
    private AppSettings _settings = start;

    public Task<AppSettings> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(_settings);

    public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        _settings = settings;
        return Task.CompletedTask;
    }

    public Task UpdateAsync(Func<AppSettings, AppSettings> change, CancellationToken cancellationToken)
    {
        _settings = change(_settings);
        return Task.CompletedTask;
    }
}
