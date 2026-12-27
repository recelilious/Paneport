// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Files;

/// <summary>
/// Keeps the renames of the file manager apart from a game and from the start of the downloads, which work on the
/// same files (docs/design/file-manager.md section 3). The app has one, which it gives to all of them.
/// </summary>
public sealed class FileWorkGate : IDisposable
{
    private readonly SemaphoreSlim _renames = new(1, 1);
    private Func<Task>? _recovery;

    /// <summary>
    /// Waits until what an ended run of the app left is put right, and until the file manager renames nothing.
    /// Whoever passes has made known before that it uses the files, as a launch does with its phase: the file
    /// manager looks once more before its first rename, so none begins afterwards.
    /// </summary>
    /// <param name="cancellationToken">Gives the wait up.</param>
    /// <returns>A task that completes when the files are at rest.</returns>
    public async Task PassAsync(CancellationToken cancellationToken)
    {
        if (_recovery is { } recovery)
        {
            await recovery().WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        await _renames.WaitAsync(cancellationToken).ConfigureAwait(false);
        _ = _renames.Release();
    }

    /// <inheritdoc/>
    public void Dispose() => _renames.Dispose();

    // The file manager tells what puts an ended run right.
    internal void Follow(Func<Task> recovery) => _recovery = recovery;

    // Held by the file manager from its last look at the files until its renames are done or taken back.
    internal async Task<IDisposable> EnterAsync(CancellationToken cancellationToken)
    {
        await _renames.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Held(_renames);
    }

    private sealed class Held(SemaphoreSlim renames) : IDisposable
    {
        public void Dispose() => _ = renames.Release();
    }
}
