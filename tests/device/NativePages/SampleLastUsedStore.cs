// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;

namespace Paneport.DeviceTest.NativePages;

// The times of use as given; nothing adds to them.
internal sealed class SampleLastUsedStore(IReadOnlyDictionary<TitleId, LastUse> uses) : ILastUsedStore
{
    public event EventHandler? Changed
    {
        add
        {
        }

        remove
        {
        }
    }

    public IReadOnlyDictionary<TitleId, LastUse> Snapshot { get; } = uses;

    public bool ReadFailed => false;

    public Task LoadAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task PlayedAsync(TitleId id) => Task.CompletedTask;

    public Task ArrivedAsync(TitleId id) => Task.CompletedTask;

    public Task RemovedAsync(TitleId id, PrefixMode? prefix) => Task.CompletedTask;

    public Task ForgetAsync(IReadOnlyCollection<TitleId> ids) => Task.CompletedTask;
}
