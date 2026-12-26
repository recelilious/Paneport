// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;

namespace Paneport.Tests.Fakes;

// iOS's own pages of the file manager. A test sets what the picker gives, and can hold the share sheet and the
// preview open with a gate.
internal sealed class FakeFilePages : IFilePages
{
    // What the next pick gives; null for a pick that the user gave up.
    public IReadOnlyList<string>? Picks { get; set; }

    public int Picked { get; private set; }

    public int PicksDisposed { get; private set; }

    public List<IReadOnlyList<string>> Shared { get; } = [];

    public List<string> Previewed { get; } = [];

    public TaskCompletionSource? ShareGate { get; set; }

    public TaskCompletionSource? PreviewGate { get; set; }

    public Task<IPickedFiles?> PickAsync()
    {
        Picked++;
        return Task.FromResult<IPickedFiles?>(Picks is { } paths ? new Chosen(this, paths) : null);
    }

    public Task ShareAsync(IReadOnlyList<string> paths)
    {
        Shared.Add(paths);
        return ShareGate?.Task ?? Task.CompletedTask;
    }

    public Task PreviewAsync(string path)
    {
        Previewed.Add(path);
        return PreviewGate?.Task ?? Task.CompletedTask;
    }

    private sealed class Chosen(FakeFilePages pages, IReadOnlyList<string> paths) : IPickedFiles
    {
        public IReadOnlyList<string> Paths => paths;

        public void Dispose() => pages.PicksDisposed++;
    }
}
