// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Files;

/// <summary>
/// Keeps the renames of the file manager apart from a game and from the start of the downloads, which work on the
/// same files, and the deletion of a title's Windows files apart from what reads them for long
/// (docs/design/file-manager.md section 3). The app has one, which it gives to all of them.
/// </summary>
public sealed class FileWorkGate : IDisposable
{
    private readonly SemaphoreSlim _renames = new(1, 1);
    private readonly Lock _readLock = new();
    private Func<Task>? _recovery;

    // Under _readLock: how many works read the files, how many deletions keep them out, and what lets
    // them in again after the last of these.
    private int _reading;
    private int _keptOut;
    private TaskCompletionSource? _letIn;

    /// <summary>Gets whether a work that <see cref="ReadAsync"/> let in is under way. Any thread may ask.</summary>
    public bool IsRead
    {
        get
        {
            lock (_readLock)
            {
                return _reading > 0;
            }
        }
    }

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

    /// <summary>
    /// Makes known that a work reads files for long, such as a copy or an export of the saves. It waits while a
    /// deletion keeps such works out.
    /// </summary>
    /// <param name="cancellationToken">Gives the wait up.</param>
    /// <returns>What is disposed once the work has read its last file.</returns>
    public async Task<IDisposable> ReadAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            Task letIn;
            lock (_readLock)
            {
                if (_letIn is null)
                {
                    _reading++;
                    return new Entered(EndRead);
                }

                letIn = _letIn.Task;
            }

            await letIn.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Keeps the works of <see cref="ReadAsync"/> out while files that they could read are deleted. It waits for
    /// none, since a copy can take minutes.
    /// </summary>
    /// <returns>What lets them in again, or null when one is under way: nothing may be deleted then.</returns>
    public IDisposable? TryKeepOut()
    {
        lock (_readLock)
        {
            if (_reading > 0)
            {
                return null;
            }

            _keptOut++;
            _letIn ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return new Entered(LetIn);
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _renames.Dispose();

    // The file manager tells what puts an ended run right.
    internal void Follow(Func<Task> recovery) => _recovery = recovery;

    // Held by the file manager from its last look at the files until its renames are done or taken back.
    internal async Task<IDisposable> EnterAsync(CancellationToken cancellationToken)
    {
        await _renames.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Entered(() => _ = _renames.Release());
    }

    private void EndRead()
    {
        lock (_readLock)
        {
            _reading--;
        }
    }

    private void LetIn()
    {
        lock (_readLock)
        {
            if (--_keptOut == 0)
            {
                _letIn!.SetResult();
                _letIn = null;
            }
        }
    }

    // Leaves once, however often it is disposed.
    private sealed class Entered(Action leave) : IDisposable
    {
        private Action? _leave = leave;

        public void Dispose() => Interlocked.Exchange(ref _leave, null)?.Invoke();
    }
}
