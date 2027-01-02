// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;

namespace Paneport.Core.Receiving;

// A part that arrives, and the move into the Import folder once everything is there.
internal sealed partial class Transfer
{
    private async Task<TransferReply> PartAsync(
        int list, long at, long length, IPartBytes bytes, CancellationToken cancellationToken)
    {
        bool deleting;
        lock (_lock)
        {
            deleting = _deleting > 0;
        }

        if (deleting || !_read || Status.Step != TransferStep.Receiving || list != _list
            || _unfinished is not { } positions)
        {
            return new TransferReply(Status, TransferRefusal.NoList);
        }

        if (_options.GameRuns())
        {
            return new TransferReply(Status, TransferRefusal.ProgramRuns);
        }

        if (at != positions.At || length < 1 || length > positions.Until - at)
        {
            return new TransferReply(ShowReceiving(), TransferRefusal.Position);
        }

        var need = Need(positions);
        if (Short(need) is var tooLittle and > 0)
        {
            return new TransferReply(ShowReceiving(tooLittle), TransferRefusal.NoSpace);
        }

        _ = ShowReceiving();
        try
        {
            using (var writer = new PartWriter(_folder, positions, at))
            {
                for (var left = length; left > 0;)
                {
                    var piece = await bytes.ReadAsync(cancellationToken).ConfigureAwait(false);
                    if (piece.IsEmpty)
                    {
                        throw new OperationCanceledException("The part ended before its last byte.");
                    }

                    piece = piece[..(int)Math.Min(piece.Length, left)];
                    left -= piece.Length;
                    while (!piece.IsEmpty)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (_options.GameRuns())
                        {
                            return new TransferReply(Status, TransferRefusal.ProgramRuns);
                        }

                        var count = Math.Min(piece.Length, PieceBytes);
                        writer.Write(piece.Span[..count]);
                        piece = piece[count..];
                        _ = ShowReceiving();
                    }
                }
            }

            return positions.Have == positions.Total
                ? await EndAsync().ConfigureAwait(false)
                : new TransferReply(Status);
        }
        catch (Exception exception) when (IsDisk(exception))
        {
            var refusal = Failed("Writing a part", exception, 0, out var missing);
            return new TransferReply(ShowReceiving(missing), refusal);
        }
    }

    // The status says that the end runs for just as long as it does, however it ends: Have equals
    // Total meanwhile, and so it does after a last step that failed.
    private async Task<TransferReply> EndAsync()
    {
        SayEnding(true);
        try
        {
            return await MoveInAsync().ConfigureAwait(false);
        }
        finally
        {
            SayEnding(false);
        }
    }

    private void SayEnding(bool ending)
    {
        lock (_lock)
        {
            _status = _status with { IsEnding = ending };
        }
    }

    // Brings a transfer of which everything has arrived into the Import folder. Nothing ends this early: it is
    // over in a moment, and half of it would only have to be done again.
    private async Task<TransferReply> MoveInAsync()
    {
        var positions = _unfinished!;
        var list = positions.List;
        try
        {
            var all = list.Files.Select(list.PathInNew).ToHashSet(StringComparer.Ordinal);
            _folder.Tidy(all, CancellationToken.None);
            foreach (var file in list.Files.Where(file => file.Size == 0))
            {
                _folder.MakeEmpty(list.PathInNew(file));
            }

            if (!IsWhole(positions))
            {
                Say(LogLevel.Warning, "The files on the disk are not those of the list, so the rest is awaited.");
                return new TransferReply(ShowReceiving());
            }

            // Only now, because whatever is empty was deleted above.
            foreach (var folder in list.Folders)
            {
                _folder.MakeEmptyFolder(list.PathInNew(folder));
            }

            _folder.Freeze();
            string arrived;
            using (await _options.Gate.EnterAsync(CancellationToken.None).ConfigureAwait(false))
            {
                if (_options.GameRuns())
                {
                    _folder.Unfreeze();
                    return new TransferReply(ShowReceiving(), TransferRefusal.ProgramRuns);
                }

                arrived = _folder.Arrive(list.Name, !list.IsZip, _import);
            }

            _unfinished = null;
            Arrived(list, arrived, _list);
            return new TransferReply(Status);
        }
        catch (Exception exception) when (IsDisk(exception))
        {
            var refusal = Failed("Moving what has arrived", exception, 0, out var missing);
            return new TransferReply(ShowReceiving(missing), refusal);
        }
    }

    // Compares every length with the list, and takes those of the disk where one differs.
    private bool IsWhole(TransferPositions positions)
    {
        var disk = _folder.Measure();
        var list = positions.List;
        var whole = true;
        for (var i = 0; i < list.Files.Count; i++)
        {
            var size = list.Files[i].Size;
            var found = disk.TryGetValue(list.PathInNew(list.Files[i]), out var entry);
            if (!found || entry!.Size != size)
            {
                var length = found && entry!.Size < size ? entry.Size : 0;
                positions.Set(i, length, length);
                whole = false;
            }
        }

        if (!whole)
        {
            positions.Refresh();
        }

        return whole;
    }

    // The files are in the Import folder: the transfer is done, whatever becomes of what is left of it.
    private void Arrived(TransferList list, string destination, int number)
    {
        try
        {
            _folder.Forget();
        }
        catch (Exception exception) when (IsDisk(exception))
        {
            Say(LogLevel.Warning, $"What is left of the transfer stays: {exception.GetType().Name}.");
        }

        var total = list.Files.Sum(file => file.Size);
        Say(LogLevel.Information, $"A transfer of {list.Files.Count} files and {total} bytes is complete.");
        var done = new TransferStatus
        {
            Step = TransferStep.Done,
            List = number,
            Name = list.Name,
            IsZip = list.IsZip,
            Have = total,
            Total = total,
            ArrivedAt = destination,
        };
        _arrived = list.Choice is { } choice ? (choice, done) : null;
        _ = Show(done, 0);
    }
}
