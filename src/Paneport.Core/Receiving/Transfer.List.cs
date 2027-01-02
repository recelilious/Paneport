// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;
using Paneport.Core.Logging;
using Paneport.Core.Storage;

namespace Paneport.Core.Receiving;

// A list that arrives: what it would change, the question to the player, and taking it.
internal sealed partial class Transfer
{
    private async Task<TransferReply> ListAsync(TransferList list, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // The page sends its list again when it did not hear what became of it. This one has arrived, whatever
        // happened since; a player who chooses the same folder again sends another number.
        if (_arrived is { } arrived && arrived.Choice == list.Choice)
        {
            return new TransferReply(arrived.Done);
        }

        if (_options.GameRuns())
        {
            return new TransferReply(Status, TransferRefusal.ProgramRuns);
        }

        // A new list takes the place of one that is asked about, and begins anew after a transfer that is done.
        if (_asked is not null)
        {
            _asked = null;
            ShowIdle();
        }

        ForgetArrival();
        var need = 0L;
        try
        {
            ReadDisk();
            if (_unfinished is { } old && (old.List.Name != list.Name || old.List.Kind != list.Kind))
            {
                if (!old.HoldsNothing)
                {
                    return new TransferReply(Status, TransferRefusal.OtherFolder);
                }

                // There is nothing to lose, so it gives way without a question.
                _folder.Delete();
                _unfinished = null;
                _ = ShowIdle();
            }

            var change = Compare(list);
            need = Math.Max(Need(change.Positions) - change.Lost, 0);
            if (Short(need) is var missing and > 0)
            {
                return new TransferReply(ShowShort(need, missing), TransferRefusal.NoSpace);
            }

            if (change.Lost > 0 && _unfinished is { } there)
            {
                _asked = list;
                _list = ++_lists;
                var asking = new TransferStatus
                {
                    Step = TransferStep.Asking,
                    List = _list,
                    Name = list.Name,
                    IsZip = list.IsZip,
                    Have = there.Have,
                    Total = there.Total,
                    Lost = change.Lost,
                };
                return new TransferReply(Show(asking, need));
            }

            return await TakeAsync(change, ++_lists, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Some files of a changed list can be gone, and the memory has to know it.
            Heal();
            ShowIdle();
            throw;
        }
        catch (Exception exception) when (IsDisk(exception))
        {
            var refusal = Failed("Taking a list", exception, need, out var missing);
            return new TransferReply(ShowIdle(need, missing), refusal);
        }
    }

    // What a list would keep of the unfinished one, and how much of what has arrived it would throw away.
    private Change Compare(TransferList list)
    {
        var positions = new TransferPositions(list);
        var keep = new HashSet<string>(StringComparer.Ordinal);
        if (_unfinished is not { } old)
        {
            return new Change(positions, keep, 0, []);
        }

        var disk = _folder.Measure();
        var before = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < old.List.Files.Count; i++)
        {
            before[old.List.Files[i].Path] = i;
        }

        for (var i = 0; i < list.Files.Count; i++)
        {
            var file = list.Files[i];
            var path = list.PathInNew(file);
            if (before.TryGetValue(file.Path, out var index) && old.List.Files[index] == file
                && disk.TryGetValue(path, out var entry) && entry.Size <= file.Size)
            {
                keep.Add(path);
                positions.Set(i, Math.Min(old.HaveOf(index), entry.Size), entry.Size);
            }
        }

        positions.Refresh();
        var lost = disk.Where(entry => !keep.Contains(entry.Key)).Sum(entry => entry.Value.Size);
        return new Change(positions, keep, lost, disk);
    }

    private async Task<TransferReply> TakeAsync(Change change, int number, CancellationToken cancellationToken)
    {
        var positions = change.Positions;
        var list = positions.List;
        if (_unfinished is not { } old)
        {
            _folder.Sweep();
            _isEarlier = false;
            Write(list);
        }
        else
        {
            _folder.Unfreeze();

            // First the files go, then the new list comes: the other order would let the new list take an old
            // file of the same size for its own.
            _folder.Tidy(change.Keep, cancellationToken);
            if (!old.List.IsSame(list))
            {
                Write(list);
            }
        }

        if (_isEarlier)
        {
            // Only the app may have ended, or the whole phone: then the last bytes may not be what was sent.
            var newest = Enumerable.Range(0, list.Files.Count)
                .Where(i => positions.HaveOf(i) > 0)
                .OrderByDescending(i => change.Disk[list.PathInNew(list.Files[i])].Modified)
                .ThenByDescending(i => i);
            positions.TakeAgain(newest.ToList(), _options.TakenAgain);
            _isEarlier = false;
        }

        _unfinished = positions;
        _list = number;
        var there = $"{positions.Have} of {positions.Total} bytes are there";
        Say(LogLevel.Information, $"A list of {list.Files.Count} files is taken: {there}.");
        var status = ShowReceiving();
        return positions.Have == positions.Total
            ? await EndAsync().ConfigureAwait(false)
            : new TransferReply(status);
    }

    private void Write(TransferList list)
    {
        _folder.WriteList(list);
        _options.Storage.MarkAgain(StorageLayout.Receiving);
    }

    private async Task AnswerCoreAsync(bool sendAgain)
    {
        // A session that runs leaves the question as it is: nothing is thrown away meanwhile.
        if (_asked is not { } list || (sendAgain && _options.GameRuns()))
        {
            return;
        }

        if (!sendAgain)
        {
            _asked = null;
            ShowIdle();
            return;
        }

        var need = 0L;
        try
        {
            var change = Compare(list);
            need = Math.Max(Need(change.Positions) - change.Lost, 0);
            if (Short(need) is var missing and > 0)
            {
                // The question stays, so that the page says what is missing and then waits for the answer again.
                _ = ShowShort(need, missing);
                return;
            }

            _asked = null;
            _ = await TakeAsync(change, _list, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsDisk(exception))
        {
            _asked = null;
            _ = Failed("Taking a list", exception, need, out var missing);
            _ = ShowIdle(need, missing);
        }
    }

    // What a list would change.
    private sealed record Change(
        TransferPositions Positions, HashSet<string> Keep, long Lost, Dictionary<string, DiskEntry> Disk);
}
