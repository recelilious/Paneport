// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Storage;

namespace Paneport.Core.Receiving;

/// <summary>
/// The one transfer from a computer, on the disk (docs/design/receiving.md section 6). The length of each file is
/// the only record of what has arrived, so that an end of the app at any moment loses nothing.
/// </summary>
internal sealed partial class Transfer : ITransfer, IDisposable
{
    // Between two looks for a session, and between two statuses.
    private const int PieceBytes = 256 * 1024;

    private const long BytesPerFile = 4096;
    private const string LogSource = nameof(Transfer);

    private readonly TransferOptions _options;
    private readonly TransferFolder _folder;
    private readonly string _import;
    private readonly Lazy<Task> _recovery;

    // One call at a time works on the disk and on the fields below.
    private readonly SemaphoreSlim _gate = new(1, 1);

    // The unfinished transfer: what list.json says. Null without one.
    private TransferPositions? _unfinished;
    private TransferList? _asked;

    // What arrived last in this run of the app: the number of the choice that it came from, and what was said then.
    private (string Choice, TransferStatus Done)? _arrived;

    // False until the disk could be read.
    private bool _read;

    // There are files of an earlier run of the app, whose last bytes have not been taken again yet.
    private bool _isEarlier;
    private int _lists;
    private int _list;

    // What follows is read and written under _lock, which is never held for long.
    private readonly Lock _lock = new();
    private TransferStatus _status = TransferStatus.Nothing;

    // How many bytes have to be free on the phone for what is awaited.
    private long _need;
    private CancellationTokenSource _ending = new();
    private int _deleting;

    internal Transfer(TransferOptions options, IFileOps? files = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        var container = Path.GetFullPath(options.ContainerRoot);
        var receiving = StorageLayout.PathOf(container, StorageLayout.Receiving);
        _folder = new TransferFolder(receiving, files ?? new PhysicalFileOps());
        _import = StorageLayout.PathOf(container, StorageLayout.Import);
        _recovery = new Lazy<Task>(() => Task.Run(PutRightAsync));
    }

    /// <inheritdoc/>
    public TransferStatus Status
    {
        get
        {
            lock (_lock)
            {
                return _status;
            }
        }
    }

    /// <inheritdoc/>
    public TransferStatus Look()
    {
        TransferStatus seen;
        long need;
        lock (_lock)
        {
            seen = _status;
            need = _need;
        }

        var missing = Short(need);
        lock (_lock)
        {
            // A status that came in meanwhile is the newer one.
            if (ReferenceEquals(_status, seen) && seen.Short != missing)
            {
                _status = seen with { Short = missing };
            }

            return _status;
        }
    }

    /// <inheritdoc/>
    public Task<TransferReply> TakeListAsync(ReadOnlyMemory<byte> json, CancellationToken cancellationToken) =>
        Task.Run(
            async () =>
            {
                await RecoverAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
                var list = TransferList.Read(json.Span, _folder.NewFolder, out var refusal, out var file);
                if (list is null)
                {
                    return new TransferReply(Status, refusal, file);
                }

                await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    return await ListAsync(list, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    _ = _gate.Release();
                }
            },
            cancellationToken);

    /// <inheritdoc/>
    public Task<TransferReply> TakePartAsync(
        int list, long at, long length, IPartBytes bytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        CancellationToken ending;
        lock (_lock)
        {
            ending = _ending.Token;
        }

        return Task.Run(
            async () =>
            {
                using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, ending);
                await RecoverAsync().WaitAsync(either.Token).ConfigureAwait(false);
                await _gate.WaitAsync(either.Token).ConfigureAwait(false);
                try
                {
                    return await PartAsync(list, at, length, bytes, either.Token).ConfigureAwait(false);
                }
                finally
                {
                    _ = _gate.Release();
                }
            },
            cancellationToken);
    }

    /// <summary>
    /// Puts right what an ended run of the app left. It runs once; the others wait for it. It never throws.
    /// </summary>
    internal Task RecoverAsync() => _recovery.Value;

    /// <summary>
    /// The player's answer to the question about the list of that number: true throws away what
    /// does not fit it. An answer about a list that another one has replaced does nothing.
    /// </summary>
    internal Task AnswerAsync(int list, bool sendAgain) => AnswerAsync((int?)list, sendAgain);

    /// <summary>
    /// Answers whatever is asked, for whoever drops the question by leaving the page.
    /// </summary>
    internal Task AnswerAsync(bool sendAgain) => AnswerAsync(null, sendAgain);

    private Task AnswerAsync(int? list, bool sendAgain) =>
        Task.Run(async () =>
        {
            await RecoverAsync().ConfigureAwait(false);
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                // Under the gate, where no other list can come between the look and the answer.
                if (list is null || list == _list)
                {
                    await AnswerCoreAsync(sendAgain).ConfigureAwait(false);
                }
            }
            finally
            {
                _ = _gate.Release();
            }
        });

    /// <summary>Deletes what has arrived, for the player who asked for it. It ends a part that runs.</summary>
    internal Task DeleteAsync() =>
        Task.Run(async () =>
        {
            await RecoverAsync().ConfigureAwait(false);
            CancellationTokenSource ended;
            lock (_lock)
            {
                // A part that gets the gate before this call does must not start to write.
                _deleting++;
                ended = _ending;
                _ending = new CancellationTokenSource();
            }

            try
            {
                await ended.CancelAsync().ConfigureAwait(false);
                await _gate.WaitAsync().ConfigureAwait(false);
                try
                {
                    DeleteCore();
                }
                finally
                {
                    _ = _gate.Release();
                }
            }
            finally
            {
                lock (_lock)
                {
                    _deleting--;
                }
            }
        });

    /// <summary>Turns the step Done into None, once the player's page has gone on.</summary>
    internal void ForgetArrival()
    {
        lock (_lock)
        {
            if (_status.Step == TransferStep.Done)
            {
                _status = TransferStatus.Nothing;
                _need = 0;
            }
        }
    }

    // For the end of the app: waits for the work that is at the disk now, which Dispose must not
    // overtake.
    internal async Task SettleAsync()
    {
        if (_recovery.IsValueCreated)
        {
            await _recovery.Value.ConfigureAwait(false);
        }

        await _gate.WaitAsync().ConfigureAwait(false);
        _ = _gate.Release();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _gate.Dispose();
        lock (_lock)
        {
            _ending.Dispose();
        }
    }

    private static bool IsDisk(Exception exception) => exception is IOException or UnauthorizedAccessException;

    // The room for what is not on the disk yet. Where everything has its place there, none is needed.
    private static long Need(TransferPositions positions)
    {
        if (positions.Unwritten == 0 && positions.Absent == 0)
        {
            return 0;
        }

        var besides = (BytesPerFile * positions.Absent) + GameImporter.SpaceMargin;
        return positions.Unwritten > long.MaxValue - besides ? long.MaxValue : positions.Unwritten + besides;
    }

    // Free space that is not known counts as enough, as for the file manager.
    private long Short(long need) =>
        need > 0 && _options.FreeBytes(_options.ContainerRoot) is { } free && need > free ? need - free : 0;

    // No list is taken: the status says what lies on the phone, if anything. A transfer of which nothing has
    // arrived gives way to any other, so it is not spoken of.
    private TransferStatus ShowIdle(long need = 0, long missing = 0)
    {
        var status = _unfinished is { HoldsNothing: false } positions
            ? new TransferStatus
            {
                Name = positions.List.Name,
                IsZip = positions.List.IsZip,
                Have = positions.Have,
                Total = positions.Total,
            }
            : TransferStatus.Nothing;
        return Show(status with { Short = missing }, need);
    }

    private TransferStatus ShowReceiving(long missing = 0)
    {
        // A list that could not be written leaves nothing to receive.
        if (_unfinished is not { } positions)
        {
            return ShowIdle(0, missing);
        }

        var status = new TransferStatus
        {
            Step = TransferStep.Receiving,
            List = _list,
            Name = positions.List.Name,
            IsZip = positions.List.IsZip,
            At = positions.At,
            Until = positions.Until,
            Have = positions.Have,
            Total = positions.Total,
            Short = missing,
        };
        return Show(status, Need(positions));
    }

    // A list that is refused for its size changes nothing, but its need is kept, so that Look can tell when there
    // is room.
    private TransferStatus ShowShort(long need, long missing) => Show(Status with { Short = missing }, need);

    private TransferStatus Show(TransferStatus status, long need)
    {
        lock (_lock)
        {
            _need = need;
            _status = status;
            return status;
        }
    }

    private void Say(LogLevel level, string message) => _options.Log.Write(level, LogSource, message);
}
